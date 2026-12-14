using System;
using System.Net;
using System.Net.Sockets;
using ClassicUO.Utility.Logging;

// MobileUO: TODO: namespace feature not available in Unity's C#
namespace ClassicUO.Network.Socket
{
    sealed class TcpSocketWrapper : SocketWrapper
    {
        private TcpClient _socket;
        private bool _disconnectNotified;

        public override bool IsConnected
        {
            get
            {
                try
                {
                    var client = _socket?.Client;
                    if (client == null)
                    {
                        return false;
                    }

                    return client.Connected
                        && !(client.Poll(0, SelectMode.SelectRead) && client.Available == 0);
                }
                catch (SocketException)
                {
                    return false;
                }
                catch (ObjectDisposedException)
                {
                    return false;
                }
            }
        }

        public override EndPoint LocalEndPoint => _socket?.Client?.LocalEndPoint;


        public override void Connect(Uri uri)
        {
            if (IsConnected)
                return;

            _disconnectNotified = false;
            _socket?.Dispose();
            _socket = new TcpClient();
            _socket.NoDelay = true;

            try
            {
                _socket.Connect(uri.Host, uri.Port);

                if (!IsConnected)
                {
                    InvokeOnError(SocketError.NotConnected);

                    return;
                }

                InvokeOnConnected();
            }
            catch (SocketException socketEx)
            {
                Log.Error($"error while connecting {socketEx}");
                InvokeOnError(socketEx.SocketErrorCode);
            }
            catch (Exception ex)
            {
                Log.Error($"error while connecting {ex}");
                InvokeOnError(SocketError.SocketError);
            }
        }

        public override void Send(byte[] buffer, int offset, int count)
        {
            var stream = _socket.GetStream();
            stream.Write(buffer, offset, count);
            stream.Flush();
        }

        public override int Read(byte[] buffer)
        {
            var client = _socket?.Client;
            if (client == null)
                return 0;

            try
            {
                if (!client.Connected || (client.Poll(0, SelectMode.SelectRead) && client.Available == 0))
                {
                    NotifyDisconnected();
                    return 0;
                }

                var available = Math.Min(buffer.Length, client.Available);
                if (available == 0)
                {
                    return 0;
                }

                var done = 0;
                var stream = _socket.GetStream();

                while (done < available)
                {
                    var toRead = Math.Min(buffer.Length, available - done);
                    var read = stream.Read(buffer, done, toRead);

                    if (read <= 0)
                    {
                        NotifyDisconnected();
                        return 0;
                    }

                    done += read;
                }

                return done;
            }
            catch (ObjectDisposedException)
            {
                NotifyDisconnected();
                return 0;
            }
        }

        private void NotifyDisconnected()
        {
            if (_disconnectNotified)
            {
                return;
            }

            _disconnectNotified = true;
            try
            {
                InvokeOnDisconnected();
            }
            finally
            {
                Disconnect();
            }
        }

        public override void Disconnect()
        {
            _disconnectNotified = true;
            _socket?.Close();
            Dispose();
        }

        public override void Dispose()
        {
            _socket?.Dispose();
        }
    }
}
