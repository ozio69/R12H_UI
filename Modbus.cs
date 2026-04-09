using NModbus;
using NModbus.Device;
using System;
using System.Net.Sockets;
// 通訊/驅動
namespace R12H_UI
{
    public sealed class ModbusClient : IDisposable
    {
        private readonly object _sync = new object();

        private readonly string _host;
        private readonly int _port;

        private TcpClient _tcpClient;
        private IModbusMaster _master;

        // Read/Write timeout (ms)
        public int TimeoutMs { get; set; } = 1000;

        // Connect timeout (ms) - 避免 Connect 卡住
        public int ConnectTimeoutMs { get; set; } = 3000;

        // 給 UI 或 log 系統用
        public Action<string> Log { get; set; }

        public ModbusClient(string host, int port)
        {
            _host = host;
            _port = port;
        }

        public bool IsConnected
        {
            get
            {
                lock (_sync)
                {
                    return _tcpClient != null && _tcpClient.Connected;
                }
            }
        }

        public void Connect()
        {
            lock (_sync)
            {
                DisconnectInternal();

                _tcpClient = new TcpClient
                {
                    ReceiveTimeout = TimeoutMs,
                    SendTimeout = TimeoutMs
                };

                try
                {
                    ConnectWithTimeout(_tcpClient, _host, _port, ConnectTimeoutMs);
                }
                catch (TimeoutException tex)
                {
                    DisconnectInternal();
                    throw;
                }
                catch (SocketException sex)
                {
                    DisconnectInternal();
                    throw;
                }
                catch (Exception ex)
                {
                    DisconnectInternal();
                    throw;
                }

                var factory = new ModbusFactory();
                _master = factory.CreateMaster(_tcpClient);

                _master.Transport.Retries = 0;
                _master.Transport.ReadTimeout = TimeoutMs;
                _master.Transport.WriteTimeout = TimeoutMs;
            }
        }

        public void EnsureConnected()
        {
            if (IsConnected) return;

            Connect();
        }        

        public ushort[] ReadHoldingRegisters(byte slaveId, ushort startAddress, ushort numberOfPoints)
        {
            lock (_sync)
            {
                EnsureConnected();

                try
                {
                    return _master.ReadHoldingRegisters(slaveId, startAddress, numberOfPoints);
                }
                catch (Exception ex)
                {
                    Log?.Invoke($"[Modbus] ReadHoldingRegisters error, will reconnect. {ex.Message}");
                    DisconnectInternal();
                    throw;
                }
            }
        }

        public ushort[] ReadInputRegisters(byte slaveId, ushort startAddress, ushort numberOfPoints)
        {
            lock (_sync)
            {
                EnsureConnected();

                try
                {
                    return _master.ReadInputRegisters(slaveId, startAddress, numberOfPoints);
                }
                catch (Exception ex)
                {
                    Log?.Invoke($"[Modbus] ReadInputRegisters error, will reconnect. {ex.Message}");
                    DisconnectInternal();
                    throw;
                }
            }
        }

        public bool[] ReadDiscreteInputs(byte slaveId, ushort startAddress, ushort numberOfPoints)
        {
            lock (_sync)
            {
                EnsureConnected();

                try
                {
                    return _master.ReadInputs(slaveId, startAddress, numberOfPoints);
                }
                catch (Exception ex)
                {
                    Log?.Invoke($"[Modbus] ReadDiscreteInputs error, will reconnect. {ex.Message}");
                    DisconnectInternal();
                    throw;
                }
            }
        }

        public void WriteSingleRegister(byte slaveId, ushort address, ushort value)
        {
            lock (_sync)
            {
                EnsureConnected();

                try
                {
                    _master.WriteSingleRegister(slaveId, address, value);
                }
                catch (Exception ex)
                {
                    DisconnectInternal();
                    throw;
                }
            }
        }

        public void Dispose()
        {
            lock (_sync)
            {
                DisconnectInternal();
            }
        }

        private static void ConnectWithTimeout(TcpClient client, string host, int port, int timeoutMs)
        {
            IAsyncResult ar = null;

            try
            {
                ar = client.BeginConnect(host, port, null, null);

                using (var wh = ar.AsyncWaitHandle)
                {
                    if (!wh.WaitOne(timeoutMs))
                    {
                        try { client.Close(); } catch { }
                        throw new TimeoutException($"No response within {timeoutMs}ms.");
                    }
                }

                client.EndConnect(ar);
            }
            catch
            {
                // 若 BeginConnect 後立刻丟例外，或 EndConnect 丟例外，都往外拋
                throw;
            }
        }

        private void DisconnectInternal()
        {
            try { _master?.Dispose(); } catch { }
            _master = null;

            try { _tcpClient?.Close(); } catch { }
            try { _tcpClient?.Dispose(); } catch { }
            _tcpClient = null;
        }
    }
}
