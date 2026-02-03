using System.Net.Sockets;
using System.Threading.Channels;

namespace MessengerServer.TcpServer
{
    /// <summary>
    /// 클라이언트 세션 - System.Threading.Channels를 이용한 고성능 전송 큐
    /// Producer-Consumer 패턴으로 패킷 송수신 처리
    /// </summary>
    public class ClientSession : IDisposable
    {
        private readonly TcpClient _client;
        private readonly NetworkStream _stream;
        private readonly Channel<BinaryPacket> _sendQueue;
        private readonly CancellationTokenSource _cts;
        private readonly string _endPoint;
        
        public int? UserId { get; set; }
        public string EndPoint => _endPoint;
        public bool IsConnected => _client.Connected && !_cts.Token.IsCancellationRequested;

        // 이벤트 핸들러
        public event Func<BinaryPacket, Task>? OnPacketReceived;
        public event Func<Task>? OnDisconnected;

        public ClientSession(TcpClient client)
        {
            _client = client;
            _stream = client.GetStream();
            _endPoint = client.Client.RemoteEndPoint?.ToString() ?? "Unknown";
            _cts = new CancellationTokenSource();
            
            // Bounded Channel 생성 (최대 100개 패킷 대기)
            var options = new BoundedChannelOptions(100)
            {
                FullMode = BoundedChannelFullMode.Wait, // 큐가 가득 차면 대기
                SingleReader = true,  // 단일 소비자 (SendLoop만)
                SingleWriter = false  // 여러 생산자 (브로드캐스트 등)
            };
            _sendQueue = Channel.CreateBounded<BinaryPacket>(options);
        }

        /// <summary>
        /// 세션 시작 (수신/송신 루프 시작)
        /// </summary>
        public void Start()
        {
            _ = Task.Run(ReceiveLoopAsync, _cts.Token);
            _ = Task.Run(SendLoopAsync, _cts.Token);
            
            Console.WriteLine($"[SESSION] 시작: {_endPoint}");
        }

        /// <summary>
        /// 수신 루프 (패킷을 받아서 이벤트 발생)
        /// </summary>
        private async Task ReceiveLoopAsync()
        {
            try
            {
                while (!_cts.Token.IsCancellationRequested && _client.Connected)
                {
                    var packet = await BinaryPacket.ReadFromStreamAsync(_stream);
                    if (packet == null)
                    {
                        Console.WriteLine($"[SESSION] 정상 종료: {_endPoint}");
                        break;
                    }

                    // 패킷 수신 이벤트 발생
                    if (OnPacketReceived != null)
                    {
                        await OnPacketReceived(packet);
                    }
                }
            }
            catch (OperationCanceledException)
            {
                Console.WriteLine($"[SESSION] 취소됨: {_endPoint}");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[SESSION] 수신 오류 ({_endPoint}): {ex.Message}");
            }
            finally
            {
                await DisconnectAsync();
            }
        }

        /// <summary>
        /// 송신 루프 (큐에서 패킷을 꺼내서 실제 전송)
        /// Consumer 역할
        /// </summary>
        private async Task SendLoopAsync()
        {
            try
            {
                var reader = _sendQueue.Reader;
                
                while (await reader.WaitToReadAsync(_cts.Token))
                {
                    while (reader.TryRead(out var packet))
                    {
                        try
                        {
                            byte[] data = packet.Serialize();
                            await _stream.WriteAsync(data, 0, data.Length, _cts.Token);
                            await _stream.FlushAsync(_cts.Token);
                            
                            Console.WriteLine($"[SESSION] 전송 완료: {_endPoint}, Command={packet.CommandId}, Size={data.Length} bytes");
                        }
                        catch (Exception ex)
                        {
                            Console.WriteLine($"[SESSION] 전송 실패 ({_endPoint}): {ex.Message}");
                            throw;
                        }
                    }
                }
            }
            catch (OperationCanceledException)
            {
                Console.WriteLine($"[SESSION] 송신 루프 취소: {_endPoint}");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[SESSION] 송신 오류 ({_endPoint}): {ex.Message}");
            }
        }

        /// <summary>
        /// 패킷을 전송 큐에 추가 (Producer 역할)
        /// 비동기로 큐에 넣고 즉시 반환 (논블로킹)
        /// </summary>
        public async Task<bool> SendAsync(BinaryPacket packet, CancellationToken cancellationToken = default)
        {
            if (!IsConnected)
            {
                return false;
            }

            try
            {
                await _sendQueue.Writer.WriteAsync(packet, cancellationToken);
                return true;
            }
            catch (ChannelClosedException)
            {
                Console.WriteLine($"[SESSION] 전송 큐 닫힘: {_endPoint}");
                return false;
            }
            catch (OperationCanceledException)
            {
                Console.WriteLine($"[SESSION] 전송 취소: {_endPoint}");
                return false;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[SESSION] 전송 실패 ({_endPoint}): {ex.Message}");
                return false;
            }
        }

        /// <summary>
        /// 패킷을 전송 큐에 추가 (동기 버전, TryWrite 사용)
        /// </summary>
        public bool TrySend(BinaryPacket packet)
        {
            if (!IsConnected)
            {
                return false;
            }

            return _sendQueue.Writer.TryWrite(packet);
        }

        /// <summary>
        /// 연결 종료
        /// </summary>
        public async Task DisconnectAsync()
        {
            if (_cts.IsCancellationRequested)
            {
                return;
            }

            try
            {
                _cts.Cancel();
                
                // 전송 큐 닫기
                _sendQueue.Writer.Complete();
                
                // 연결 종료 이벤트
                if (OnDisconnected != null)
                {
                    await OnDisconnected();
                }
                
                Console.WriteLine($"[SESSION] 종료: {_endPoint}");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[SESSION] 종료 오류 ({_endPoint}): {ex.Message}");
            }
        }

        public void Dispose()
        {
            _cts.Cancel();
            _cts.Dispose();
            _stream.Dispose();
            _client.Dispose();
        }
    }
}
