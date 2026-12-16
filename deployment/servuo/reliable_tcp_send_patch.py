"""Fix partial TCP writes and send queue handoff without changing UO protocol."""
import argparse
import re
from pathlib import Path

OLD_ON_SEND = "        private void OnSend(Task<int> task)\n        {\n            try\n            {\n                if (task.IsFaulted)\n                {\n                    throw task.Exception;\n                }\n\n                var bytes = task.Result;\n\n                if (bytes <= 0)\n                {\n                    Dispose(false);\n                    return;\n                }\n\n                m_NextCheckActivity = Core.TickCount + 90000;\n\n                if (m_CoalesceSleep >= 0)\n                {\n                    Thread.Sleep(m_CoalesceSleep);\n                }\n\n                SendQueue.Gram gram;\n\n                lock (m_SendQueue)\n                {\n                    gram = m_SendQueue.Dequeue();\n\n                    if (gram == null && m_SendQueue.IsFlushReady)\n                    {\n                        gram = m_SendQueue.CheckFlushReady();\n                    }\n                }\n\n                if (gram != null)\n                {\n                    try\n                    {\n                        var segment = new ArraySegment<byte>(gram.Buffer, 0, gram.Length);\n\n                        _ = Socket.SendAsync(segment, SocketFlags.None).ContinueWith(OnSend);\n                    }\n                    catch (Exception ex)\n                    {\n                        TraceException(ex);\n                        Dispose(false);\n                    }\n                }\n                else\n                {\n                    lock (_SendLock)\n                    {\n                        _Sending = false;\n                    }\n                }\n            }\n            catch (Exception)\n            {\n                Dispose(false);\n            }\n        }\n\n"
NEW_ON_SEND = "        // UltimaStyle: retain every byte of a queued gram across short TCP sends.\n        private int _reportedShortSend;\n\n        private async Task<int> SendWholeGramAsync(SendQueue.Gram gram)\n        {\n            var socket = Socket;\n            if (socket == null)\n                throw new ObjectDisposedException(nameof(Socket));\n\n            // The queue owns pooled buffers, which may be released on disconnect.\n            // A send owns its snapshot until every byte has been accepted by TCP.\n            byte[] data = new byte[gram.Length];\n            System.Buffer.BlockCopy(gram.Buffer, 0, data, 0, data.Length);\n\n            int offset = 0;\n            while (offset < data.Length)\n            {\n                int remaining = data.Length - offset;\n                int sent = await socket.SendAsync(\n                    new ArraySegment<byte>(data, offset, remaining), SocketFlags.None).ConfigureAwait(false);\n\n                if (sent <= 0 || sent > remaining)\n                    throw new IOException(\"Incomplete TCP send\");\n\n                if (sent < remaining && Interlocked.Exchange(ref _reportedShortSend, 1) == 0)\n                    Console.WriteLine(\"NetworkSend: short send {0}/{1}; completing remaining bytes.\", sent, remaining);\n\n                offset += sent;\n            }\n\n            return offset;\n        }\n\n        private void OnSend(Task<int> task)\n        {\n            try\n            {\n                if (task.IsFaulted)\n                    throw task.Exception;\n\n                if (task.Result <= 0)\n                {\n                    Dispose(false);\n                    return;\n                }\n\n                m_NextCheckActivity = Core.TickCount + 90000;\n\n                if (m_CoalesceSleep >= 0)\n                    Thread.Sleep(m_CoalesceSleep);\n\n                // Serialize completion, enqueue and flush with the same lock order.\n                lock (_SendLock)\n                {\n                    if (Socket == null || m_Disposing)\n                    {\n                        _Sending = false;\n                        return;\n                    }\n\n                    SendQueue.Gram gram;\n                    lock (m_SendQueue)\n                    {\n                        gram = m_SendQueue.Dequeue();\n                        if (gram == null && m_SendQueue.IsFlushReady)\n                            gram = m_SendQueue.CheckFlushReady();\n                    }\n\n                    if (gram != null)\n                        _ = SendWholeGramAsync(gram).ContinueWith(OnSend);\n                    else\n                        _Sending = false;\n                }\n            }\n            catch (Exception ex)\n            {\n                if (!m_Disposing)\n                    TraceException(ex);\n                Dispose(false);\n            }\n        }\n\n"
OLD_CLEAR = "                if (!ns.m_SendQueue.IsEmpty)\n                {\n                    ns.m_SendQueue.Clear();\n                }"
NEW_CLEAR = "                lock (ns._SendLock)\n                {\n                    lock (ns.m_SendQueue)\n                    {\n                        if (!ns.m_SendQueue.IsEmpty)\n                            ns.m_SendQueue.Clear();\n                    }\n                    ns._Sending = false;\n                }"
OLD_RELEASE = "                _pool.Enqueue(this);\n\n                ReleaseBuffer(_buffer);"
NEW_RELEASE = "                // Release this gram's buffer before publishing the gram for reuse.\n                byte[] buffer = _buffer;\n                _buffer = null;\n                _length = 0;\n                ReleaseBuffer(buffer);\n                _pool.Enqueue(this);"
SEND = r"var segment = new ArraySegment<byte>\(gram.Buffer, 0, gram.Length\);\n\s*\n\s*_ = Socket.SendAsync\(segment, SocketFlags.None\).ContinueWith\(OnSend\);"

def read(path):
    raw = path.read_bytes()
    return raw.decode("utf-8-sig").replace("\r\n", "\n"), b"\r\n" in raw, raw.startswith(b"\xef\xbb\xbf")

def write(path, source, crlf, bom):
    path.write_bytes(source.replace("\n", "\r\n" if crlf else "\n").encode("utf-8-sig" if bom else "utf-8"))

def replace_once(source, old, new):
    if source.count(old) != 1:
        raise SystemExit("Unexpected server networking source")
    return source.replace(old, new, 1)

def apply(root):
    state = root / "Server/Network/NetState.cs"
    queue = root / "Server/Network/SendQueue.cs"
    s, sc, sb = read(state)
    q, qc, qb = read(queue)
    if NEW_ON_SEND in s and NEW_CLEAR in s and NEW_RELEASE in q:
        if re.search(SEND, s) or s.count("SendWholeGramAsync(gram).ContinueWith(OnSend)") != 3:
            raise SystemExit("Unexpected patched send paths")
        print("Reliable TCP send patch already applied")
        return
    s = replace_once(s, OLD_ON_SEND, NEW_ON_SEND)
    s = replace_once(s, OLD_CLEAR, NEW_CLEAR)
    s, count = re.subn(SEND, "_ = SendWholeGramAsync(gram).ContinueWith(OnSend);", s)
    if count != 2 or s.count("SendWholeGramAsync(gram).ContinueWith(OnSend)") != 3:
        raise SystemExit("Unexpected native send paths")
    q = replace_once(q, OLD_RELEASE, NEW_RELEASE)
    write(state, s, sc, sb)
    write(queue, q, qc, qb)
    print("Reliable TCP send: complete short writes, atomic queue handoff, safe pooled buffer release")

if __name__ == "__main__":
    p = argparse.ArgumentParser()
    p.add_argument("root", type=Path)
    p.add_argument("--apply", action="store_true", required=True)
    apply(p.parse_args().root)
