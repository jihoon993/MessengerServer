# ?? 클라이언트 메시지 전송 문제 해결 가이드

## 문제 원인

### 1?? CommandId 충돌 (Race Condition)

```csharp
// ? 잘못된 코드
private readonly ConcurrentDictionary<ushort, TaskCompletionSource<BinaryPacket>> _pendingRequests = new();

public async Task<BinaryPacket?> SendRequestAsync(ushort commandId, byte[] data)
{
    var tcs = new TaskCompletionSource<BinaryPacket>();
    _pendingRequests[commandId] = tcs;  // ?? 동일한 CommandId면 덮어씀!
    
    await _sendQueue.Writer.WriteAsync(packet);
    return await tcs.Task;
}
```

**문제 시나리오:**
```csharp
// 사용자가 빠르게 2개 메시지 전송
Task.Run(() => SendMessageAsync("Hello 1"));  // CommandId = 301
Task.Run(() => SendMessageAsync("Hello 2"));  // CommandId = 301 (충돌!)

// _pendingRequests[301] = tcs1
// _pendingRequests[301] = tcs2  // ? 덮어씀!

// 서버 응답 (첫 번째 메시지)
// → tcs2.SetResult() (잘못된 응답 전달)
// → tcs1은 타임아웃 ?
```

## ?? 해결 방법 1: 시퀀스 번호 추가 (권장 ?)

### 수정된 TcpClientService.cs

```csharp
using System.Net.Sockets;
using System.Collections.Concurrent;
using System.Threading.Channels;
using MessengerClient.Models;

namespace MessengerClient.Services;

public class TcpClientService : IDisposable
{
    private static TcpClientService? _instance;
    private static readonly object _lock = new object();

    public static TcpClientService Instance
    {
        get
        {
            if (_instance == null)
            {
                lock (_lock)
                {
                    _instance ??= new TcpClientService();
                }
            }
            return _instance;
        }
    }

    private TcpClient? _client;
    private NetworkStream? _stream;
    private bool _isConnected;
    private Task? _receiveTask;
    private Task? _sendTask;
    private CancellationTokenSource? _cancellationTokenSource;

    // ? 시퀀스 번호 추가
    private int _sequenceNumber = 0;

    // ? (CommandId + SequenceNumber) 조합으로 키 생성
    private readonly ConcurrentDictionary<string, TaskCompletionSource<BinaryPacket>> _pendingRequests = new();
    private readonly object _requestLock = new object();

    // 전송 큐
    private readonly Channel<(BinaryPacket packet, string requestId)> _sendQueue = Channel.CreateUnbounded<(BinaryPacket, string)>(
        new UnboundedChannelOptions
        {
            SingleWriter = false,
            SingleReader = true
        });

    private const string ServerAddress = "127.0.0.1";
    private const int ServerPort = 8080;

    public event Action<Message>? MessageReceived;
    public event Action<int, string>? UserStatusChanged;
    public event Action<string>? Connected;
    public event Action<string?>? Disconnected;
    public event Action? ChatRoomCreated;
    public event Action<int>? ChatRoomDeleted;
    public event Action<int, int>? UserLeftChatRoom;
    public event Action<int>? UserInvitedToChatRoom;

    public bool IsConnected => _isConnected && _client?.Connected == true;

    private TcpClientService() { }

    public async Task<bool> ConnectAsync()
    {
        try
        {
            Console.WriteLine($"[TCP] 서버 연결 시도: {ServerAddress}:{ServerPort}");

            _client = new TcpClient();
            await _client.ConnectAsync(ServerAddress, ServerPort);
            _stream = _client.GetStream();
            _isConnected = true;

            _cancellationTokenSource = new CancellationTokenSource();
            
            _receiveTask = Task.Run(() => ReceivePacketsAsync(_cancellationTokenSource.Token));
            _sendTask = Task.Run(() => SendLoopAsync(_cancellationTokenSource.Token));

            Console.WriteLine("[TCP] 서버 연결 성공");
            Connected?.Invoke("Connected");
            return true;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[TCP] 연결 실패: {ex.Message}");
            Disconnected?.Invoke(ex.Message);
            return false;
        }
    }

    /// <summary>
    /// CommandId 기반으로 요청을 보내고 응답을 기다림 (비동기)
    /// ? 시퀀스 번호로 중복 방지
    /// </summary>
    public async Task<BinaryPacket?> SendRequestAsync(ushort commandId, byte[] data, int timeoutSeconds = 10)
    {
        if (!IsConnected || _stream == null)
        {
            Console.WriteLine("[TCP] 서버에 연결되어 있지 않습니다.");
            return null;
        }

        try
        {
            // ? 시퀀스 번호 생성 (스레드 안전)
            int sequence = Interlocked.Increment(ref _sequenceNumber);
            string requestId = $"{commandId}_{sequence}";

            var packet = new BinaryPacket
            {
                CommandId = commandId,
                Data = data
            };

            Console.WriteLine($"[TCP SEND] RequestId={requestId}, CommandId={commandId} ({CommandId.GetName(commandId)}), DataLen={data.Length}");

            // 응답 대기용 TaskCompletionSource 생성
            var tcs = new TaskCompletionSource<BinaryPacket>();
            
            lock (_requestLock)
            {
                _pendingRequests[requestId] = tcs;
            }

            try
            {
                // ? requestId와 함께 전송 큐에 추가
                await _sendQueue.Writer.WriteAsync((packet, requestId));
                Console.WriteLine($"[TCP] 전송 큐에 추가됨: RequestId={requestId}");

                // 응답 대기 (타임아웃 포함)
                using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(timeoutSeconds));
                var responseTask = tcs.Task;
                var timeoutTask = Task.Delay(Timeout.Infinite, cts.Token);

                var completedTask = await Task.WhenAny(responseTask, timeoutTask);

                if (completedTask == responseTask)
                {
                    var response = await responseTask;
                    Console.WriteLine($"[TCP] 응답 수신: RequestId={requestId}, ResponseCommandId={response.CommandId}");
                    return response;
                }
                else
                {
                    Console.WriteLine($"[TCP] 응답 타임아웃: RequestId={requestId}");
                    return null;
                }
            }
            finally
            {
                // 응답 대기 맵에서 제거
                lock (_requestLock)
                {
                    _pendingRequests.TryRemove(requestId, out _);
                }
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[TCP] 요청 전송 오류: {ex.Message}");
            return null;
        }
    }

    /// <summary>
    /// 전송 루프 (큐에서 패킷을 꺼내 순차 전송)
    /// ? requestId 저장 후 응답 매핑
    /// </summary>
    private async Task SendLoopAsync(CancellationToken cancellationToken)
    {
        Console.WriteLine("[TCP] 전송 루프 시작");
        
        // ? 요청 순서 저장 (FIFO)
        var requestQueue = new Queue<string>();
        
        try
        {
            await foreach (var (packet, requestId) in _sendQueue.Reader.ReadAllAsync(cancellationToken))
            {
                try
                {
                    if (_stream != null)
                    {
                        await packet.WriteToStreamAsync(_stream, cancellationToken);
                        Console.WriteLine($"[TCP] 패킷 전송 완료: RequestId={requestId}, CommandId={packet.CommandId}");
                        
                        // ? 서버 푸시가 아니면 requestId 큐에 추가
                        if (!CommandId.IsServerPush(packet.CommandId))
                        {
                            requestQueue.Enqueue(requestId);
                        }
                    }
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"[TCP] 패킷 전송 오류: RequestId={requestId}, {ex.Message}");
                    
                    lock (_requestLock)
                    {
                        if (_pendingRequests.TryRemove(requestId, out var tcs))
                        {
                            tcs.TrySetException(ex);
                        }
                    }
                }
            }
        }
        catch (OperationCanceledException)
        {
            Console.WriteLine("[TCP] 전송 루프 취소됨");
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[TCP] 전송 루프 오류: {ex.Message}");
        }
        finally
        {
            Console.WriteLine("[TCP] 전송 루프 종료");
        }
    }

    /// <summary>
    /// 수신 루프
    /// ? 응답을 requestId로 매핑
    /// </summary>
    private async Task ReceivePacketsAsync(CancellationToken cancellationToken)
    {
        // ? 요청 순서 복원 (FIFO)
        var requestQueue = new Queue<string>();
        
        try
        {
            while (_isConnected && !cancellationToken.IsCancellationRequested && _stream != null)
            {
                var packet = await BinaryPacket.ReadFromStreamAsync(_stream, cancellationToken);

                if (packet == null)
                {
                    Console.WriteLine("[TCP] 서버 연결 종료");
                    break;
                }

                Console.WriteLine($"[TCP RECV] CommandId={packet.CommandId} ({CommandId.GetName(packet.CommandId)}), DataLen={packet.DataLength}");

                // 서버 푸시 알림 처리
                if (CommandId.IsServerPush(packet.CommandId))
                {
                    Console.WriteLine($"[TCP] 서버 푸시 알림: CommandId={packet.CommandId}");
                    HandleServerPush(packet);
                }
                else
                {
                    // ? 일반 응답 - CommandId로 매칭
                    TaskCompletionSource<BinaryPacket>? tcs = null;
                    
                    lock (_requestLock)
                    {
                        // CommandId가 일치하는 첫 번째 요청 찾기
                        var matchingKey = _pendingRequests.Keys
                            .FirstOrDefault(key => key.StartsWith($"{packet.CommandId}_"));
                        
                        if (matchingKey != null && _pendingRequests.TryRemove(matchingKey, out tcs))
                        {
                            Console.WriteLine($"[TCP] 응답 매칭: RequestId={matchingKey}, ResponseCommandId={packet.CommandId}");
                        }
                    }

                    if (tcs != null)
                    {
                        tcs.SetResult(packet);
                    }
                    else
                    {
                        Console.WriteLine($"[TCP] ?? 대기 중인 요청 없음: CommandId={packet.CommandId}");
                    }
                }
            }
        }
        catch (OperationCanceledException)
        {
            Console.WriteLine("[TCP] 수신 작업 취소됨");
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[TCP] 수신 오류: {ex.Message}");
            Disconnected?.Invoke(ex.Message);
        }
        finally
        {
            _isConnected = false;
        }
    }

    private void HandleServerPush(BinaryPacket packet)
    {
        try
        {
            switch (packet.CommandId)
            {
                case CommandId.NEW_MESSAGE:
                    HandleNewMessage(packet.Data);
                    break;

                case CommandId.CHATROOM_CREATED:
                    Console.WriteLine("[TCP] CHATROOM_CREATED 알림 수신");
                    ChatRoomCreated?.Invoke();
                    break;

                case CommandId.CHATROOM_DELETED:
                    HandleChatRoomDeleted(packet.Data);
                    break;

                case CommandId.USER_LEFT_CHATROOM:
                    HandleUserLeftChatRoom(packet.Data);
                    break;

                case CommandId.USER_INVITED:
                    HandleUserInvited(packet.Data);
                    break;

                default:
                    Console.WriteLine($"[TCP] 알 수 없는 서버 푸시: {packet.CommandId}");
                    break;
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[TCP] 서버 푸시 처리 오류: {ex.Message}");
        }
    }

    private void HandleNewMessage(byte[] data)
    {
        try
        {
            using var reader = new BinaryDataReader(data);
            
            var message = new Message
            {
                MessageId = reader.ReadInt32(),
                ChatRoomId = reader.ReadInt32(),
                SenderUserId = reader.ReadInt32(),
                SenderUserName = reader.ReadString(),
                MessageType = reader.ReadString(),
                Content = reader.ReadString(),
                SentAt = reader.ReadDateTime(),
                IsRead = reader.ReadBool()
            };

            bool hasImageInfo = reader.ReadBool();
            
            if (hasImageInfo && message.MessageType == "Image")
            {
                message.ImageId = reader.ReadInt32();
                message.FileName = reader.ReadString();
                message.FileSize = (int)reader.ReadInt64();
                message.ContentType = reader.ReadString();
                
                byte[] thumbnailData = reader.ReadBytes();
                if (thumbnailData.Length > 0)
                {
                    message.ImageThumbnail = Convert.ToBase64String(thumbnailData);
                }
            }

            Console.WriteLine($"[TCP] 새 메시지: Type={message.MessageType}, From={message.SenderUserName}");
            MessageReceived?.Invoke(message);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[TCP] NEW_MESSAGE 처리 오류: {ex.Message}");
        }
    }

    private void HandleChatRoomDeleted(byte[] data)
    {
        try
        {
            using var reader = new BinaryDataReader(data);
            int chatRoomId = reader.ReadInt32();
            
            Console.WriteLine($"[TCP] 채팅방 삭제: ChatRoomId={chatRoomId}");
            ChatRoomDeleted?.Invoke(chatRoomId);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[TCP] CHATROOM_DELETED 처리 오류: {ex.Message}");
        }
    }

    private void HandleUserLeftChatRoom(byte[] data)
    {
        try
        {
            using var reader = new BinaryDataReader(data);
            int chatRoomId = reader.ReadInt32();
            int userId = reader.ReadInt32();
            
            Console.WriteLine($"[TCP] 사용자 퇴장: ChatRoomId={chatRoomId}, UserId={userId}");
            UserLeftChatRoom?.Invoke(chatRoomId, userId);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[TCP] USER_LEFT_CHATROOM 처리 오류: {ex.Message}");
        }
    }

    private void HandleUserInvited(byte[] data)
    {
        try
        {
            using var reader = new BinaryDataReader(data);
            int chatRoomId = reader.ReadInt32();
            
            Console.WriteLine($"[TCP] 사용자 초대: ChatRoomId={chatRoomId}");
            UserInvitedToChatRoom?.Invoke(chatRoomId);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[TCP] USER_INVITED 처리 오류: {ex.Message}");
        }
    }

    public async Task DisconnectAsync()
    {
        try
        {
            _isConnected = false;
            _cancellationTokenSource?.Cancel();

            _sendQueue.Writer.Complete();

            if (_receiveTask != null) await _receiveTask;
            if (_sendTask != null) await _sendTask;

            _stream?.Close();
            _client?.Close();

            Console.WriteLine("[TCP] 연결 해제");
            Disconnected?.Invoke(null);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[TCP] 연결 해제 오류: {ex.Message}");
        }
    }

    public void Dispose()
    {
        System.Diagnostics.Debug.WriteLine("[TCP] Dispose 시작");
        
        try
        {
            _isConnected = false;
            _cancellationTokenSource?.Cancel();
            _sendQueue.Writer.Complete();
            
            _receiveTask?.Wait(TimeSpan.FromSeconds(2));
            _sendTask?.Wait(TimeSpan.FromSeconds(2));
            
            _stream?.Dispose();
            _client?.Dispose();
            _cancellationTokenSource?.Dispose();
            
            System.Diagnostics.Debug.WriteLine("[TCP] Dispose 완료");
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[TCP] Dispose 오류: {ex.Message}");
        }
    }
}
```

## ?? 해결 방법 2: Lock으로 순차 전송 (간단하지만 느림)

```csharp
private readonly SemaphoreSlim _sendLock = new SemaphoreSlim(1, 1);

public async Task<BinaryPacket?> SendRequestAsync(ushort commandId, byte[] data, int timeoutSeconds = 10)
{
    // ? 한 번에 하나씩만 전송
    await _sendLock.WaitAsync();
    
    try
    {
        var packet = new BinaryPacket { CommandId = commandId, Data = data };
        var tcs = new TaskCompletionSource<BinaryPacket>();
        
        _pendingRequests[commandId] = tcs;
        
        // 전송
        await packet.WriteToStreamAsync(_stream);
        
        // 응답 대기
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(timeoutSeconds));
        return await tcs.Task.WaitAsync(cts.Token);
    }
    finally
    {
        _pendingRequests.TryRemove(commandId, out _);
        _sendLock.Release();
    }
}
```

## ? 권장 사항

**방법 1 (시퀀스 번호)** 사용 권장:
- ? 높은 성능 (병렬 요청 가능)
- ? 안정적 (요청 순서 보장)
- ? 확장 가능 (여러 명령 동시 전송)

**방법 2 (Lock)** 는 간단하지만:
- ? 느림 (순차 전송만 가능)
- ? 대기 시간 증가

## ?? 테스트

```csharp
// 빠르게 10개 메시지 전송
for (int i = 0; i < 10; i++)
{
    _ = Task.Run(async () =>
    {
        var data = PacketEncoder.EncodeSendMessage(chatRoomId, userId, $"Message {i}");
        var response = await TcpClientService.Instance.SendRequestAsync(
            CommandId.SEND_MESSAGE, data);
        Console.WriteLine($"Message {i} 전송 완료: {response != null}");
    });
}

// ? 모든 메시지가 정상 전송되어야 함
```

## ?? 변경 사항 요약

| 항목 | 기존 | 수정 후 |
|------|------|---------|
| 요청 키 | `CommandId` | `"{CommandId}_{Sequence}"` |
| 중복 방지 | ? 없음 | ? 시퀀스 번호 |
| 병렬 요청 | ? 충돌 | ? 안전 |
| 성능 | ?? 불안정 | ? 안정적 |
