// SPDX-License-Identifier: BSD-2-Clause

using ClassicUO.Network.Encryption;
using ClassicUO.Utility;
using ClassicUO.Utility.Logging;
using System;
using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using ClassicUO.Network.Socket;

namespace ClassicUO.Network
{
    internal sealed class NetClient
    {
        private const int BUFF_SIZE = 0x10000;

        private readonly byte[] _compressedBuffer = new byte[4096];
        private readonly byte[] _uncompressedBuffer = new byte[BUFF_SIZE];
        private readonly byte[] _sendingBuffer = new byte[4096];
        private readonly Huffman _huffman = new Huffman();
        private bool _isCompressionEnabled;
        private uint? _localIP;
        private readonly CircularBuffer _sendStream;
        private SocketWrapper _socket = null;
        private SocketWrapperType? _socketType;


        public NetClient()
        {
            Statistics = new NetStatistics(this);
            _sendStream = new CircularBuffer();
        }

        public static NetClient Socket { get; private set; } = new();

        public EncryptionType Load(ClientVersion clientVersion, EncryptionType encryption)
        {
            PacketsTable = new PacketsTable(clientVersion);

            if (encryption != 0)
            {
                Encryption = new EncryptionHelper(clientVersion);
                Log.Trace("Calculating encryption by client version...");
                Log.Trace($"encryption: {Encryption.EncryptionType}");

                if (Encryption.EncryptionType != encryption)
                {
                    Log.Warn($"Encryption found: {Encryption.EncryptionType}");
                    encryption = Encryption.EncryptionType;
                }
            }

            return encryption;
        }


        public bool IsConnected => _socket != null && _socket.IsConnected;
        public NetStatistics Statistics { get; }
        public EncryptionHelper? Encryption { get; private set; }
        public PacketsTable PacketsTable { get; private set; }

        public uint LocalIP
        {
            get
            {
                if (!_localIP.HasValue)
                {
                    try
                    {
                        byte[] addressBytes = (_socket?.LocalEndPoint as IPEndPoint)?.Address.MapToIPv4().GetAddressBytes();

                        if (addressBytes != null && addressBytes.Length != 0)
                        {
                            _localIP = (uint)(addressBytes[0] | (addressBytes[1] << 8) | (addressBytes[2] << 16) | (addressBytes[3] << 24));
                        }

                        if (!_localIP.HasValue || _localIP == 0)
                        {
                            _localIP = 0x100007f;
                        }
                    }
                    catch (Exception ex)
                    {
                        Log.Error($"error while retriving local endpoint address: \n{ex}");

                        _localIP = 0x100007f;
                    }
                }

                return _localIP.Value;
            }
        }


        public event EventHandler Connected;
        public event EventHandler<SocketError> Disconnected;

        private void SetupSocket(SocketWrapperType wrapperType)
        {
            _socket?.Dispose();
            _localIP = null;

            _socket = wrapperType switch
            {
                SocketWrapperType.TcpSocket => new TcpSocketWrapper(),
                SocketWrapperType.WebSocket => new WebSocketWrapper(),
                _ => throw new ArgumentOutOfRangeException(nameof(wrapperType), wrapperType, null)
            };

            _socket.OnConnected += (o, e) =>
            {
                Statistics.Reset();
                Connected?.Invoke(this, EventArgs.Empty);
            };

            _socket.OnDisconnected += (_, _) => Disconnected?.Invoke(this, SocketError.Success);
            _socket.OnError += (_, e) => Disconnected?.Invoke(this, e);
        }

        public void Connect(string ip, ushort port)
        {
            _sendStream.Clear();
            _huffman.Reset();
            Statistics.Reset();
            _isCompressionEnabled = false;
            _localIP = null;

            if (string.IsNullOrEmpty(ip))
                throw new ArgumentNullException(nameof(ip));

            var isWebsocketAddress = ip.ToLowerInvariant().Substring(0, 2) is "ws" or "wss";
            var addr = $"{(isWebsocketAddress ? "" : "tcp://")}{ip}:{port}";

            if (!Uri.TryCreate(addr, UriKind.RelativeOrAbsolute, out var uri))
                throw new UriFormatException($"NetClient::Connect() invalid Uri {addr}");

            Log.Trace($"Connecting to {uri}");

            // First connected socket sets the type for any future sockets.
            // This prevents the client from swapping from WS -> TCP on game server login
            SetupSocket(_socketType ??= isWebsocketAddress ? SocketWrapperType.WebSocket : SocketWrapperType.TcpSocket);
            _socket.Connect(uri);
        }

        public void Disconnect()
        {
            _isCompressionEnabled = false;
            Statistics.Reset();
            _socket.Disconnect();
        }

        public void EnableCompression()
        {
            _isCompressionEnabled = true;
            _huffman.Reset();
            _sendStream.Clear();
        }


        public ArraySegment<byte> CollectAvailableData()
        {
            if (_socket == null)
            {
                return ArraySegment<byte>.Empty;
            }

            try
            {
                var size = _socket.Read(_compressedBuffer);

                if (size <= 0)
                {
                    return ArraySegment<byte>.Empty;
                }

                Statistics.TotalBytesReceived += (uint)size;

                var segment = new ArraySegment<byte>(_compressedBuffer, 0, size);
                var span = _compressedBuffer.AsSpan(0, size);

                ProcessEncryption(span);

                return DecompressBuffer(segment);
            }
            catch (SocketException ex)
            {
                Log.Error("socket error when receving:\n" + ex);

                Disconnect();
                Disconnected?.Invoke(this, ex.SocketErrorCode);
            }
            catch (Exception ex)
            {
                if (ex.InnerException is SocketException socketEx)
                {
                    Log.Error("main exception:\n" + ex);
                    Log.Error("socket error when receving:\n" + socketEx);

                    Disconnect();
                    Disconnected?.Invoke(this, socketEx.SocketErrorCode);
                }
                else
                {
                    Log.Error("fatal error when receving:\n" + ex);

                    Disconnect();
                    Disconnected?.Invoke(this, SocketError.SocketError);

                    throw;
                }
            }

            return ArraySegment<byte>.Empty;
        }

        public void Flush()
        {
            ProcessSend();
            Statistics.Update();
        }

        // Synchronous automatic action scope. Capture only known combat/item
        // packets; unrelated manual traffic and safety cleanup stay on the native path.
        [ThreadStatic] private static System.Collections.Generic.List<byte[]> _autoActionPackets;
        [ThreadStatic] private static uint _autoActionToken;

        internal void BeginAutoAction(uint token)
        {
            if (_autoActionPackets != null) throw new InvalidOperationException("Nested auto action scope");
            _autoActionToken = token;
            _autoActionPackets = new System.Collections.Generic.List<byte[]>(2);
        }

        internal void EndAutoAction(bool completed)
        {
            var packets = _autoActionPackets;
            uint token = _autoActionToken;
            _autoActionPackets = null;
            _autoActionToken = 0;
            if (!completed || token == 0 || packets == null || packets.Count == 0 || packets.Count > 2) return;
            foreach (var packet in packets) if (packet.Length < 5 || packet.Length > 64) return;
            if (packets.Count == 2 && (packets[0][0] != 0x07 || packets[1][0] != 0x08)) return;
            if (packets.Count == 1 && (packets[0][0] == 0x07 || packets[0][0] == 0x08)) return;
            int size = 11;
            foreach (var packet in packets) size += 1 + packet.Length;
            var envelope = new byte[size];
            envelope[0] = 0xBF;
            envelope[1] = (byte)(size >> 8);
            envelope[2] = (byte)size;
            envelope[3] = 0x7F;
            envelope[4] = 0x13;
            envelope[5] = 2;
            envelope[6] = (byte)(token >> 24);
            envelope[7] = (byte)(token >> 16);
            envelope[8] = (byte)(token >> 8);
            envelope[9] = (byte)token;
            envelope[10] = (byte)packets.Count;
            int offset = 11;
            foreach (var packet in packets)
            {
                envelope[offset++] = (byte)packet.Length;
                Array.Copy(packet, 0, envelope, offset, packet.Length);
                offset += packet.Length;
            }
            Send(envelope, true);
        }

        private static bool IsAutoActionPacket(Span<byte> message)
        {
            switch (message[0])
            {
                case 0x05: case 0x06: case 0x07: case 0x08:
                case 0x12: case 0x6C: case 0xD7: return true;
                case 0xBF:
                    return message.Length >= 5 && message[3] == 0
                        && (message[4] == 0x1C || message[4] == 0x09 || message[4] == 0x0A);
                default: return false;
            }
        }

        public void Send(Span<byte> message, bool ignorePlugin = false, bool skipEncryption = false)
        {
            if (!IsConnected || message.IsEmpty)
            {
                return;
            }

            if (_autoActionPackets != null && IsAutoActionPacket(message))
            {
                // Invalid/oversized batches must never escape as unverified native actions.
                if (message.Length >= 5 && message.Length <= 64 && _autoActionPackets.Count < 3)
                    _autoActionPackets.Add(message.ToArray());
                else if (_autoActionPackets.Count < 3)
                    _autoActionPackets.Add(new byte[1]);
                return;
            }

            if (!ignorePlugin && !Plugin.ProcessSendPacket(ref message))
            {
                return;
            }

            if (message.IsEmpty)
                return;

            PacketLogger.Default?.Log(message, true);

            if (!skipEncryption)
            {
                Encryption?.Encrypt(!_isCompressionEnabled, message, message, message.Length);
            }

            lock (_sendStream)
            {
                //_socket.Send(data, 0, length);
                _sendStream.Enqueue(message);
            }

            Statistics.TotalBytesSent += (uint)message.Length;
            Statistics.TotalPacketsSent++;
        }

        private void ProcessEncryption(Span<byte> buffer)
        {
            if (!_isCompressionEnabled)
                return;

            Encryption?.Decrypt(buffer, buffer, buffer.Length);
        }

        private void ProcessSend()
        {
            if (!IsConnected)
                return;

            try
            {
                lock (_sendStream)
                {
                    while (_sendStream.Length > 0)
                    {
                        var read = _sendStream.Dequeue(_sendingBuffer, 0, _sendingBuffer.Length);

                        if (read <= 0)
                        {
                            break;
                        }

                        _socket.Send(_sendingBuffer, 0, read);
                    }
                }
            }
            catch (SocketException ex)
            {
                Log.Error("socket error when sending:\n" + ex);

                Disconnect();
                Disconnected?.Invoke(this, ex.SocketErrorCode);
            }
            catch (Exception ex)
            {
                if (ex.InnerException is SocketException socketEx)
                {
                    Log.Error("main exception:\n" + ex);
                    Log.Error("socket error when sending:\n" + socketEx);

                    Disconnect();
                    Disconnected?.Invoke(this, socketEx.SocketErrorCode);
                }
                else
                {
                    Log.Error("fatal error when sending:\n" + ex);

                    Disconnect();
                    Disconnected?.Invoke(this, SocketError.SocketError);

                    throw;
                }
            }
        }

        private ArraySegment<byte> DecompressBuffer(ArraySegment<byte> buffer)
        {
            if (!_isCompressionEnabled)
                return buffer;

            var size = 65536;

            if (!_huffman.Decompress(buffer, _uncompressedBuffer, ref size))
            {
                Disconnect();
                Disconnected?.Invoke(this, SocketError.SocketError);

                return ArraySegment<byte>.Empty;
            }

            return new ArraySegment<byte>(_uncompressedBuffer, 0, size);
        }
    }
}
