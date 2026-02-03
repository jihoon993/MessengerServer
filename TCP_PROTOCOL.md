# TCP 메신저 서버 - Binary Packet 프로토콜 명세

## 기본 설정
- **프로토콜**: Binary Packet Protocol
- **포트**: 8080
- **최대 패킷 크기**: 500KB (512,000 bytes)
- **Payload 인코딩**: UTF-8 (JSON 형태)

## Binary Packet 구조

```
┌──────────────────────────────────────────────────────────────┐
│ 4 bytes      │ 2 bytes    │ 1 byte     │ Variable Length    │
│ TotalSize    │ CommandId  │ Reserved   │ Payload (JSON)     │
│ (int32)      │ (ushort)   │ (byte)     │ (UTF-8)            │
└──────────────────────────────────────────────────────────────┘
```

### 헤더 필드:
- **TotalSize** (4 bytes, Little-Endian): 전체 패킷 크기 (헤더 포함)
- **CommandId** (2 bytes, Little-Endian): 명령 ID (0-65535)
- **Reserved** (1 byte): 예약된 필드 (추후 확장용, 기본값 0x00)
- **Payload** (가변 길이): JSON 형태의 데이터 (UTF-8 인코딩)

### 제약사항:
- **헤더 크기**: 7 bytes 고정
- **최대 패킷 크기**: 512,000 bytes (500KB)
- **최대 Payload 크기**: 511,993 bytes

### 예시:
```
TotalSize: 0x0000007B (123 bytes)
CommandId: 0x0001 (LOGIN)
Reserved: 0x00
Payload: {"UserName":"test","Password":"1234"}
```

## 명령 ID (CommandId) 정의

### 인증 관련 (1-99)
| CommandId | 명령 | 설명 |
|-----------|------|------|
| 1 | LOGIN | 로그인 |
| 2 | LOGOUT | 로그아웃 |
| 3 | REGISTER | 회원가입 |
| 4 | CHANGE_PASSWORD | 비밀번호 변경 |
| 5 | CHECK_USERNAME | 아이디 중복 확인 |

### 사용자 관련 (100-199)
| CommandId | 명령 | 설명 |
|-----------|------|------|
| 100 | SEARCH_USERS | 사용자 검색 |

### 채팅방 관련 (200-299)
| CommandId | 명령 | 설명 |
|-----------|------|------|
| 200 | GET_CHATROOMS | 채팅방 목록 조회 |
| 201 | CREATE_CHATROOM | 채팅방 생성 |
| 202 | DELETE_CHATROOM | 채팅방 삭제 |
| 203 | LEAVE_CHATROOM | 채팅방 퇴장 |
| 204 | INVITE_USERS | 사용자 초대 |

### 메시지 관련 (300-399)
| CommandId | 명령 | 설명 |
|-----------|------|------|
| 300 | GET_MESSAGES | 메시지 조회 |
| 301 | SEND_MESSAGE | 텍스트 메시지 전송 |
| 302 | SEND_IMAGE | 이미지 메시지 전송 |
| 303 | GET_IMAGE | 이미지 조회 |

### 서버 푸시 알림 (1000-1099)
| CommandId | 명령 | 설명 |
|-----------|------|------|
| 1000 | NEW_MESSAGE | 새 메시지 알림 |
| 1001 | CHATROOM_CREATED | 채팅방 생성 알림 |
| 1002 | CHATROOM_DELETED | 채팅방 삭제 알림 |
| 1003 | USER_LEFT_CHATROOM | 사용자 퇴장 알림 |
| 1004 | USER_INVITED | 사용자 초대 알림 |

### 시스템 (9000-9099)
| CommandId | 명령 | 설명 |
|-----------|------|------|
| 9000 | PING | 연결 확인 |
| 9001 | PONG | PING 응답 |
| 9999 | ERROR | 오류 응답 |

## Payload 형식 (JSON)

### 요청 Payload
```json
{
  "UserName": "사용자명",
  "Password": "비밀번호",
  "기타필드": "값"
}
```

### 응답 Payload
```json
{
  "Success": true/false,
  "Message": "메시지",
  "Data": { ... }
}
```

## 명령어별 상세 스펙

### 1. LOGIN (CommandId: 1) - 로그인
**요청 Payload:**
```json
{
  "UserName": "사용자명",
  "Password": "비밀번호"
}
```

**응답 Payload:**
```json
{
  "Success": true,
  "Message": "로그인 성공",
  "Data": {
    "UserId": 1,
    "UserName": "사용자명",
    "UserEmail": "email@example.com"
  }
}
```

### 2. LOGOUT (CommandId: 2) - 로그아웃
**요청 Payload:**
```json
{}
```

### 3. REGISTER (CommandId: 3) - 회원가입
**요청 Payload:**
```json
{
  "UserName": "사용자명",
  "Password": "비밀번호",
  "Email": "email@example.com"
}
```

### 4. SEND_MESSAGE (CommandId: 301) - 텍스트 메시지 전송
**요청 Payload:**
```json
{
  "ChatRoomId": 1,
  "SenderUserId": 1,
  "Content": "메시지 내용"
}
```

### 5. SEND_IMAGE (CommandId: 302) - 이미지 전송
**요청 Payload:**
```json
{
  "ChatRoomId": 1,
  "SenderUserId": 1,
  "FileName": "image.png",
  "FileData": "Base64EncodedImageData...",
  "ContentType": "image/png"
}
```

## C# 클라이언트 구현 예시

```csharp
using System.Net.Sockets;
using System.Text;
using System.Text.Json;

public class BinaryPacketClient
{
    private TcpClient? _client;
    private NetworkStream? _stream;
    private Thread? _receiveThread;
    private bool _isConnected;

    public event Action<BinaryPacket>? PacketReceived;

    public async Task ConnectAsync(string host, int port)
    {
        _client = new TcpClient();
        await _client.ConnectAsync(host, port);
        _stream = _client.GetStream();
        _isConnected = true;

        // 수신 스레드 시작
        _receiveThread = new Thread(ReceivePackets);
        _receiveThread.IsBackground = true;
        _receiveThread.Start();
    }

    public async Task SendPacketAsync(ushort commandId, object payloadObject)
    {
        var payloadJson = JsonSerializer.Serialize(payloadObject);
        
        var packet = new BinaryPacket
        {
            CommandId = commandId,
            Payload = payloadJson
        };

        await packet.WriteToStreamAsync(_stream!);
        Console.WriteLine($"[SEND] CommandId={commandId}, Size={packet.TotalSize} bytes");
    }

    private void ReceivePackets()
    {
        try
        {
            while (_isConnected && _client?.Connected == true)
            {
                var packet = BinaryPacket.ReadFromStreamAsync(_stream!).Result;
                
                if (packet == null)
                {
                    Console.WriteLine("[INFO] 서버 연결 종료");
                    break;
                }

                Console.WriteLine($"[RECV] CommandId={packet.CommandId}, Size={packet.TotalSize} bytes");

                // 이벤트 발생
                PacketReceived?.Invoke(packet);
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[ERROR] 수신 오류: {ex.Message}");
        }
        finally
        {
            _isConnected = false;
        }
    }

    public void Disconnect()
    {
        _isConnected = false;
        _stream?.Close();
        _client?.Close();
        _receiveThread?.Join(1000);
    }
}

// BinaryPacket 클래스 (서버와 동일한 구조)
public class BinaryPacket
{
    public const int HEADER_SIZE = 7;
    public const int MAX_PACKET_SIZE = 512_000;

    public int TotalSize { get; set; }
    public ushort CommandId { get; set; }
    public byte Reserved { get; set; } = 0x00;
    public string Payload { get; set; } = "";

    public byte[] Serialize()
    {
        byte[] payloadBytes = Encoding.UTF8.GetBytes(Payload);

        if (payloadBytes.Length > MAX_PACKET_SIZE - HEADER_SIZE)
        {
            throw new InvalidOperationException($"Payload too large: {payloadBytes.Length} bytes");
        }

        TotalSize = HEADER_SIZE + payloadBytes.Length;

        byte[] packet = new byte[TotalSize];
        int offset = 0;

        // TotalSize (4 bytes, Little-Endian)
        BitConverter.GetBytes(TotalSize).CopyTo(packet, offset);
        offset += 4;

        // CommandId (2 bytes, Little-Endian)
        BitConverter.GetBytes(CommandId).CopyTo(packet, offset);
        offset += 2;

        // Reserved (1 byte)
        packet[offset] = Reserved;
        offset += 1;

        // Payload
        payloadBytes.CopyTo(packet, offset);

        return packet;
    }

    public static async Task<BinaryPacket?> ReadFromStreamAsync(NetworkStream stream)
    {
        // 1. 헤더 읽기 (7 bytes)
        byte[] headerBuffer = new byte[HEADER_SIZE];
        int headerBytesRead = await ReadExactAsync(stream, headerBuffer, 0, HEADER_SIZE);

        if (headerBytesRead == 0)
        {
            return null; // 정상 종료
        }

        if (headerBytesRead < HEADER_SIZE)
        {
            throw new InvalidOperationException($"Incomplete header: {headerBytesRead}/{HEADER_SIZE} bytes");
        }

        // TotalSize 읽기
        int totalSize = BitConverter.ToInt32(headerBuffer, 0);

        if (totalSize < HEADER_SIZE || totalSize > MAX_PACKET_SIZE)
        {
            throw new InvalidOperationException($"Invalid packet size: {totalSize} bytes");
        }

        // 2. 전체 패킷 버퍼 할당
        byte[] packetBuffer = new byte[totalSize];
        Array.Copy(headerBuffer, packetBuffer, HEADER_SIZE);

        // 3. 나머지 데이터 읽기
        int payloadSize = totalSize - HEADER_SIZE;
        if (payloadSize > 0)
        {
            int payloadBytesRead = await ReadExactAsync(stream, packetBuffer, HEADER_SIZE, payloadSize);

            if (payloadBytesRead < payloadSize)
            {
                throw new InvalidOperationException($"Incomplete payload: {payloadBytesRead}/{payloadSize} bytes");
            }
        }

        // 4. 역직렬화
        return Deserialize(packetBuffer);
    }

    public static BinaryPacket Deserialize(byte[] data)
    {
        if (data.Length < HEADER_SIZE)
        {
            throw new ArgumentException($"Invalid packet size: {data.Length} bytes");
        }

        int offset = 0;

        int totalSize = BitConverter.ToInt32(data, offset);
        offset += 4;

        ushort commandId = BitConverter.ToUInt16(data, offset);
        offset += 2;

        byte reserved = data[offset];
        offset += 1;

        int payloadLength = totalSize - HEADER_SIZE;
        string payload = Encoding.UTF8.GetString(data, offset, payloadLength);

        return new BinaryPacket
        {
            TotalSize = totalSize,
            CommandId = commandId,
            Reserved = reserved,
            Payload = payload
        };
    }

    public async Task WriteToStreamAsync(NetworkStream stream)
    {
        byte[] data = Serialize();
        await stream.WriteAsync(data, 0, data.Length);
        await stream.FlushAsync();
    }

    private static async Task<int> ReadExactAsync(NetworkStream stream, byte[] buffer, int offset, int count)
    {
        int totalBytesRead = 0;
        while (totalBytesRead < count)
        {
            int bytesRead = await stream.ReadAsync(buffer, offset + totalBytesRead, count - totalBytesRead);
            if (bytesRead == 0)
            {
                return totalBytesRead;
            }
            totalBytesRead += bytesRead;
        }
        return totalBytesRead;
    }
}

// 사용 예시
var client = new BinaryPacketClient();
await client.ConnectAsync("127.0.0.1", 8080);

// 수신 이벤트 핸들러
client.PacketReceived += (packet) =>
{
    var response = JsonSerializer.Deserialize<TcpResponse>(packet.Payload);
    
    Console.WriteLine($"[Response] Success={response?.Success}, Message={response?.Message}");
    
    // 푸시 알림 처리
    if (packet.CommandId == 1000) // NEW_MESSAGE
    {
        var messageData = JsonSerializer.Deserialize<MessageData>(response?.Data?.ToString() ?? "{}");
        Console.WriteLine($"[NEW_MESSAGE] {messageData?.SenderName}: {messageData?.Content}");
    }
};

// 로그인 (CommandId: 1)
await client.SendPacketAsync(1, new
{
    UserName = "testuser",
    Password = "password123"
});

// 메시지 전송 (CommandId: 301)
await client.SendPacketAsync(301, new
{
    ChatRoomId = 1,
    SenderUserId = 1,
    Content = "안녕하세요!"
});

// 이미지 전송 (CommandId: 302)
var imageBytes = File.ReadAllBytes("image.png");
var imageBase64 = Convert.ToBase64String(imageBytes);

await client.SendPacketAsync(302, new
{
    ChatRoomId = 1,
    SenderUserId = 1,
    FileName = "image.png",
    FileData = imageBase64,
    ContentType = "image/png"
});
```

## 응답 모델

```csharp
public class TcpResponse
{
    public bool Success { get; set; }
    public string Message { get; set; } = "";
    public object? Data { get; set; }
}

public class MessageData
{
    public int MessageId { get; set; }
    public int ChatRoomId { get; set; }
    public int SenderUserId { get; set; }
    public string SenderName { get; set; } = "";
    public string MessageType { get; set; } = "Text";
    public string Content { get; set; } = "";
    public DateTime SentAt { get; set; }
    public bool IsRead { get; set; }
    
    // 이미지 메시지 전용 필드
    public int? ImageId { get; set; }
    public string? FileName { get; set; }
    public long? FileSize { get; set; }
    public string? ContentType { get; set; }
    public string? ThumbnailBase64 { get; set; }
}
```

## 주요 변경 사항 (JSON → Binary)

### 1. 프로토콜 구조 개선
- **이전**: Length-Prefix (4 bytes 길이 + JSON 데이터)
- **현재**: Binary Packet (7 bytes 헤더 + JSON Payload)
- **장점**: 
  - CommandId로 명령 식별 가능 (파싱 불필요)
  - 확장성 향상 (Reserved 필드)
  - 패킷 크기 제한 명확 (500KB)

### 2. 명령 식별 방식
- **이전**: JSON의 "Command" 문자열 파싱
- **현재**: 2 bytes CommandId (0-65535)
- **장점**: 파싱 오버헤드 감소, 빠른 라우팅

### 3. 최대 패킷 크기
- **명확한 제한**: 500KB (512,000 bytes)
- **검증**: 서버/클라이언트 양쪽에서 자동 검증
- **초과 시**: InvalidOperationException 발생

### 4. 이미지 전송
- **방식 유지**: Base64 인코딩 (JSON Payload 내)
- **최대 크기**: 약 5MB 이미지 → 6.67MB Base64 (500KB 초과 시 오류)
- **권장**: 이미지 압축 또는 썸네일 전송 후 원본 별도 요청

### 5. 네트워크 바이트 순서
- **Little-Endian 사용** (x86/x64 시스템 호환)
- BitConverter 사용 (자동 변환)

## 오류 처리

### 패킷 크기 초과
```
[ERROR] Payload size (700000 bytes) exceeds maximum (511993 bytes)
```
**해결**: 데이터를 여러 패킷으로 분할하거나 압축

### 헤더 불완전
```
[ERROR] Incomplete header: 5/7 bytes
```
**해결**: 네트워크 연결 확인, 재연결 시도

### 알 수 없는 CommandId
```
[ERROR] Unknown CommandId: 999
```
**해결**: 클라이언트/서버 버전 확인

## Keep-Alive 구현 (권장)

```csharp
// 클라이언트: 주기적으로 PING 전송 (20초마다)
private async Task KeepAliveAsync()
{
    while (_isConnected)
    {
        try
        {
            await Task.Delay(20000); // 20초 대기
            
            // PING 전송 (CommandId: 9000)
            await client.SendPacketAsync(9000, new { });
            Console.WriteLine("[KEEPALIVE] PING 전송");
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[ERROR] Keep-Alive 실패: {ex.Message}");
            break;
        }
    }
}
```

## 성능 비교

| 항목 | 이전 (JSON) | 현재 (Binary) | 개선 |
|------|------------|--------------|------|
| 헤더 크기 | 4 bytes | 7 bytes | +3 bytes |
| 명령 파싱 | 문자열 비교 | 정수 비교 | ~10x 빠름 |
| 패킷 검증 | 수동 | 자동 | 안전성 향상 |
| 확장성 | 제한적 | 우수 | Reserved 필드 |

## 보안 권장 사항

1. **TLS/SSL 적용**: 평문 전송 방지
2. **패킷 서명**: HMAC 추가 (Reserved 필드 활용)
3. **압축**: gzip 적용으로 대역폭 절감
4. **Rate Limiting**: DoS 공격 방지

## 문의

프로토콜 관련 문의: 서버 개발팀
