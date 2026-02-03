using Microsoft.EntityFrameworkCore;
using MessengerServer.Repositories;
using MessengerServer.Models;
using MessengerServer.Models.DTOs;
using MessengerServer.Hubs;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Serialization;

var builder = WebApplication.CreateBuilder(args);

// 모든 네트워크 인터페이스에서 수신 (클라이언트가 네트워크를 통해 접속 가능)
builder.WebHost.ConfigureKestrel(options =>
{
    options.ListenAnyIP(8080);      // HTTP만 포트 8080에서 수신
});

// Add services to the container.
builder.Services.AddRazorPages();

// SignalR 서비스 추가
builder.Services.AddSignalR();

// JSON 순환 참조 처리
builder.Services.ConfigureHttpJsonOptions(options =>
{
    options.SerializerOptions.ReferenceHandler = ReferenceHandler.IgnoreCycles;
});

// CORS 설정 추가 (클라이언트 접속 허용)
builder.Services.AddCors(options =>
{
    options.AddDefaultPolicy(policy =>
    {
        policy.SetIsOriginAllowed(_ => true)
              .AllowCredentials()
              .AllowAnyMethod()
              .AllowAnyHeader();
    });
});

// SQL Server 연결 설정
builder.Services.AddDbContext<ApplicationDbContext>(options =>
    options.UseSqlServer(builder.Configuration.GetConnectionString("DefaultConnection")));

// Repository 등록
builder.Services.AddScoped(typeof(IRepository<>), typeof(Repository<>));
builder.Services.AddScoped<IUserRepository, UserRepository>();
builder.Services.AddScoped<IChatRoomRepository, ChatRoomRepository>();
builder.Services.AddScoped<IMessageRepository, MessageRepository>();

var app = builder.Build();

// 데이터베이스 연결 확인
using (var scope = app.Services.CreateScope())
{
    var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
    try
    {
        var canConnect = context.Database.CanConnect();
        if (canConnect)
        {
            Console.WriteLine("[OK] 데이터베이스 연결 성공: SoleTopMessengerDB");
        }
        else
        {
            Console.WriteLine("[ERROR] 데이터베이스 연결 실패");
        }
    }
    catch (Exception ex)
    {
        Console.WriteLine($"[ERROR] 데이터베이스 연결 오류: {ex.Message}");
    }
}

// 클라이언트 연결 로깅 미들웨어
app.Use(async (context, next) =>
{
    var clientIP = context.Connection.RemoteIpAddress?.ToString() ?? "Unknown";
    var clientPort = context.Connection.RemotePort;
    var requestPath = context.Request.Path;
    var method = context.Request.Method;
    
    Console.WriteLine($"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] 클라이언트 접속 - IP: {clientIP}, Port: {clientPort}, 요청: {method} {requestPath}");
    
    await next();
});

app.UseCors();

// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error");
    app.UseHsts();
}

// HTTP만 사용하므로 HTTPS 리디렉션 주석
// app.UseHttpsRedirection();

app.UseStaticFiles();
app.UseRouting();
app.UseAuthorization();
app.MapRazorPages();

// SignalR Hub 매핑
app.MapHub<ChatHub>("/chathub");

// ==================== API 엔드포인트 ====================

// 로그인 API
app.MapPost("/auth/login", async (LoginRequest request, IUserRepository userRepository) =>
{
    try
    {
        var user = await userRepository.GetByUserNameAsync(request.UserName);
        
        if (user == null)
        {
            return Results.Ok(new { Success = false, Message = "존재하지 않는 아이디 입니다." });
        }

        // 비밀번호 검증
        if (user.UserPasswordHash != HashPassword(request.Password))
        {
            return Results.Ok(new { Success = false, Message = "비밀번호가 일치하지 않습니다." });
        }

        // 로그인 성공
        await userRepository.UpdateLastLoginAsync(user.UserId);
        await userRepository.UpdateUserStatusAsync(user.UserId, "Online");

        Console.WriteLine($"[LOGIN] 로그인 성공: {user.UserName} (ID: {user.UserId})");

        return Results.Ok(new
        {
            Success = true,
            Message = "로그인 성공",
            UserId = user.UserId,
            UserName = user.UserName,
            UserEmail = user.UserEmail
        });
    }
    catch (Exception ex)
    {
        Console.WriteLine($"[ERROR] 로그인 오류: {ex.Message}");
        return Results.Ok(new { Success = false, Message = $"서버 오류: {ex.Message}" });
    }
});

// 로그아웃 API
app.MapPost("/auth/logout", async (LogoutRequest request, IUserRepository userRepository) =>
{
    try
    {
        await userRepository.UpdateUserStatusAsync(request.UserId, "Offline");
        
        Console.WriteLine($"[LOGOUT] 로그아웃: UserId {request.UserId}");

        return Results.Ok(new
        {
            Success = true,
            Message = "로그아웃 성공"
        });
    }
    catch (Exception ex)
    {
        Console.WriteLine($"[ERROR] 로그아웃 오류: {ex.Message}");
        return Results.Ok(new { Success = false, Message = $"서버 오류: {ex.Message}" });
    }
});

// 회원가입 API
app.MapPost("/auth/register", async (RegisterRequest request, IUserRepository userRepository) =>
{
    try
    {
        // 중복 확인
        var existingUser = await userRepository.GetByUserNameAsync(request.UserName);
        if (existingUser != null)
        {
            return Results.Ok(new { Success = false, Message = "이미 존재하는 사용자 이름입니다." });
        }

        if (!string.IsNullOrEmpty(request.Email))
        {
            var existingEmail = await userRepository.GetByEmailAsync(request.Email);
            if (existingEmail != null)
            {
                return Results.Ok(new { Success = false, Message = "이미 사용 중인 이메일입니다." });
            }
        }

        // 사용자 생성
        var newUser = await userRepository.AddAsync(new User
        {
            UserName = request.UserName,
            UserEmail = request.Email,
            UserPasswordHash = HashPassword(request.Password),
            CreatedAt = DateTime.Now,
            Status = "Offline"
        });

        Console.WriteLine($"[REGISTER] 회원가입 완료: {newUser.UserName} (ID: {newUser.UserId})");

        return Results.Ok(new
        {
            Success = true,
            Message = "회원가입 성공",
            UserId = newUser.UserId,
            UserName = newUser.UserName
        });
    }
    catch (Exception ex)
    {
        Console.WriteLine($"[ERROR] 회원가입 오류: {ex.Message}");
        return Results.Ok(new { Success = false, Message = $"서버 오류: {ex.Message}" });
    }
});

// 비밀번호 변경 API
app.MapPost("/auth/change-password", async (ChangePasswordRequest request, IUserRepository userRepository) =>
{
    try
    {
        var user = await userRepository.GetByIdAsync(request.UserId);
        
        if (user == null)
        {
            return Results.Ok(new { Success = false, Message = "사용자를 찾을 수 없습니다." });
        }

        // 현재 비밀번호 확인
        if (user.UserPasswordHash != HashPassword(request.CurrentPassword))
        {
            return Results.Ok(new { Success = false, Message = "현재 비밀번호가 일치하지 않습니다." });
        }

        // 새 비밀번호로 변경
        await userRepository.UpdatePasswordAsync(request.UserId, HashPassword(request.NewPassword));

        Console.WriteLine($"[PASSWORD] 비밀번호 변경 완료: {user.UserName} (ID: {user.UserId})");

        return Results.Ok(new
        {
            Success = true,
            Message = "비밀번호가 변경되었습니다."
        });
    }
    catch (Exception ex)
    {
        Console.WriteLine($"[ERROR] 비밀번호 변경 오류: {ex.Message}");
        return Results.Ok(new { Success = false, Message = $"서버 오류: {ex.Message}" });
    }
});

// 아이디 중복 확인 API
app.MapGet("/auth/check-username/{userName}", async (string userName, IUserRepository userRepository) =>
{
    try
    {
        var existingUser = await userRepository.GetByUserNameAsync(userName);
        
        if (existingUser != null)
        {
            Console.WriteLine($"[CHECK] 아이디 중복: {userName}");
            return Results.Ok(new 
            { 
                Available = false, 
                Message = "이미 사용 중인 아이디입니다." 
            });
        }

        Console.WriteLine($"[CHECK] 아이디 사용 가능: {userName}");
        return Results.Ok(new 
        { 
            Available = true, 
            Message = "사용 가능한 아이디입니다." 
        });
    }
    catch (Exception ex)
    {
        Console.WriteLine($"[ERROR] 아이디 확인 오류: {ex.Message}");
        return Results.Ok(new 
        { 
            Available = false, 
            Message = $"서버 오류: {ex.Message}" 
        });
    }
});

// 접속자 조회 API
app.MapGet("/users/search", async (string term, IUserRepository userRepository) =>
{
    try
    {
        var allUsers = await userRepository.GetAllAsync();
        var filtered = allUsers.Where(u => u.UserName.Contains(term, StringComparison.OrdinalIgnoreCase)).ToList();
        return Results.Ok(filtered);
    }
    catch (Exception ex)
    {
        Console.WriteLine($"[ERROR] 사용자 검색 오류: {ex.Message}");
        return Results.Ok(new List<User>());
    }
});

// 채팅방 목록 조회 API
app.MapGet("/chatrooms/user/{userId}", async (int userId, IChatRoomRepository chatRoomRepository, ApplicationDbContext context) =>
{
    try
    {
        var chatRooms = await chatRoomRepository.GetUserChatRoomsAsync(userId);
        
        var result = new List<ChatRoomWithParticipants>();
        
        foreach (var chatRoom in chatRooms)
        {
            // 참여자 정보 조회
            var participants = await context.ChatRoomParticipants
                .Where(p => p.ChatRoomId == chatRoom.ChatRoomId)
                .Include(p => p.User)
                .Select(p => new ParticipantDto
                {
                    UserId = p.User!.UserId,
                    UserName = p.User.UserName,
                    Status = p.User.Status
                })
                .ToListAsync();
            
            // 마지막 메시지 조회
            var lastMessage = await context.Messages
                .Where(m => m.ChatRoomId == chatRoom.ChatRoomId)
                .OrderByDescending(m => m.SentAt)
                .Include(m => m.Sender)
                .Select(m => new MessageDto
                {
                    MessageId = m.MessageId,
                    Content = m.Content ?? "",
                    SentAt = m.SentAt,
                    SenderName = m.Sender!.UserName
                })
                .FirstOrDefaultAsync();
            
            result.Add(new ChatRoomWithParticipants
            {
                ChatRoomId = chatRoom.ChatRoomId,
                RoomName = chatRoom.RoomName,
                IsGroup = chatRoom.IsGroup,
                OwnerUserId = chatRoom.OwnerUserId,
                CreatedAt = chatRoom.CreatedAt,
                Participants = participants,
                LastMessage = lastMessage
            });
        }
        
        Console.WriteLine($"[CHATROOM] 채팅방 목록 조회: UserId {userId}, {result.Count}개");
        return Results.Ok(result);
    }
    catch (Exception ex)
    {
        Console.WriteLine($"[ERROR] 채팅방 조회 오류: {ex.Message}");
        return Results.Ok(new List<ChatRoomWithParticipants>());
    }
});

// 채팅방 생성 API
app.MapPost("/chatrooms/create", async (CreateChatRoomRequest request, IChatRoomRepository chatRoomRepository, ApplicationDbContext context) =>
{
    try
    {
        Console.WriteLine($"[CHATROOM] 채팅방 생성 요청 - RoomName: {request.RoomName}, IsGroup: {request.IsGroup}, OwnerUserId: {request.OwnerUserId}, Participants: {request.ParticipantIds.Count}");
        
        var chatRoom = new ChatRoom
        {
            RoomName = request.RoomName,
            IsGroup = request.IsGroup,
            OwnerUserId = request.OwnerUserId,
            CreatedAt = DateTime.Now
        };

        var created = await chatRoomRepository.AddAsync(chatRoom);

        // 참여자 추가
        foreach (var participantId in request.ParticipantIds)
        {
            context.ChatRoomParticipants.Add(new ChatRoomParticipant
            {
                ChatRoomId = created.ChatRoomId,
                UserId = participantId,
                JoinedAt = DateTime.Now
            });
        }
        await context.SaveChangesAsync();

        Console.WriteLine($"[CHATROOM] 채팅방 생성 완료: {chatRoom.RoomName} (ID: {chatRoom.ChatRoomId})");

        // 참여자 정보와 함께 반환
        var participants = await context.ChatRoomParticipants
            .Where(p => p.ChatRoomId == created.ChatRoomId)
            .Include(p => p.User)
            .Select(p => new ParticipantDto
            {
                UserId = p.User!.UserId,
                UserName = p.User.UserName,
                Status = p.User.Status
            })
            .ToListAsync();
        
        var result = new ChatRoomWithParticipants
        {
            ChatRoomId = created.ChatRoomId,
            RoomName = created.RoomName,
            IsGroup = created.IsGroup,
            OwnerUserId = created.OwnerUserId,
            CreatedAt = created.CreatedAt,
            Participants = participants,
            LastMessage = null
        };
        
        return Results.Ok(result);
    }
    catch (Exception ex)
    {
        Console.WriteLine($"[ERROR] 채팅방 생성 오류: {ex.Message}");
        Console.WriteLine($"[ERROR] StackTrace: {ex.StackTrace}");
        return Results.BadRequest(new { Success = false, Message = ex.Message });
    }
});

// 채팅 메시지 API
app.MapGet("/messages/chatroom/{chatRoomId}", async (int chatRoomId, IMessageRepository messageRepository, ApplicationDbContext context) =>
{
    try
    {
        Console.WriteLine($"[MESSAGE] 메시지 조회 시작: ChatRoom {chatRoomId}");
        
        var messages = await context.Messages
            .Where(m => m.ChatRoomId == chatRoomId)
            .Include(m => m.Sender)
            .OrderBy(m => m.SentAt)
            .Select(m => new
            {
                m.MessageId,
                m.ChatRoomId,
                m.SenderUserId,
                SenderName = m.Sender!.UserName,
                m.MessageType,
                m.Content,
                m.SentAt,
                m.IsRead
            })
            .ToListAsync();
        
        Console.WriteLine($"[MESSAGE] 메시지 조회 완료: {messages.Count}개");
        return Results.Ok(messages);
    }
    catch (Exception ex)
    {
        Console.WriteLine($"[ERROR] 메시지 조회 오류: {ex.Message}");
        Console.WriteLine($"[ERROR] StackTrace: {ex.StackTrace}");
        return Results.Ok(new List<object>());
    }
});

// 메시지 전송 API
app.MapPost("/messages/send", async (SendMessageRequest request, IMessageRepository messageRepository, IUserRepository userRepository) =>
{
    try
    {
        Console.WriteLine($"[MESSAGE] HTTP 메시지 전송 시작: ChatRoom {request.ChatRoomId}, User {request.SenderUserId}");
        
        // 유효성 검사
        if (string.IsNullOrWhiteSpace(request.Content))
        {
            Console.WriteLine($"[ERROR] 빈 메시지 내용");
            return Results.BadRequest(new { Success = false, Message = "메시지 내용이 비어있습니다." });
        }
        
        // 발신자 확인
        var sender = await userRepository.GetByIdAsync(request.SenderUserId);
        if (sender == null)
        {
            Console.WriteLine($"[ERROR] 발신자를 찾을 수 없음: UserId {request.SenderUserId}");
            return Results.BadRequest(new { Success = false, Message = "발신자를 찾을 수 없습니다." });
        }
        
        var message = new Message
        {
            ChatRoomId = request.ChatRoomId,
            SenderUserId = request.SenderUserId,
            MessageType = request.MessageType ?? "Text",
            Content = request.Content,
            SentAt = DateTime.Now,
            IsRead = false
        };

        var savedMessage = await messageRepository.AddAsync(message);
        Console.WriteLine($"[MESSAGE] HTTP 메시지 저장 완료: MessageId {savedMessage.MessageId}");

        // SenderName 포함하여 응답
        return Results.Ok(new 
        { 
            Success = true,
            MessageId = savedMessage.MessageId,
            SenderName = sender.UserName,
            SentAt = savedMessage.SentAt
        });
    }
    catch (Exception ex)
    {
        Console.WriteLine($"[ERROR] HTTP 메시지 전송 오류: {ex.Message}");
        Console.WriteLine($"[ERROR] StackTrace: {ex.StackTrace}");
        return Results.BadRequest(new { Success = false, Message = $"서버 오류: {ex.Message}" });
    }
});

// ==================== API 엔드포인트 끝 ====================
// 서버 시작 로그
Console.WriteLine("========================================");
Console.WriteLine("메신저 서버 시작됨");
Console.WriteLine("========================================");
Console.WriteLine("클라이언트 접속 URL:");
Console.WriteLine($"   로컬: http://localhost:8080");
Console.WriteLine($"   외부: http://192.168.51.176:8080");
Console.WriteLine("========================================");
Console.WriteLine("SignalR Hub URL:");
Console.WriteLine($"   로컬: http://localhost:8080/chathub");
Console.WriteLine($"   외부: http://192.168.51.176:8080/chathub");
Console.WriteLine("========================================");
Console.WriteLine("데이터베이스: 127.0.0.1 - SoleTopMessengerDB");
Console.WriteLine("========================================");
Console.WriteLine("서버 실행 중... (종료: Ctrl+C)");
Console.WriteLine();

app.Run(); // 애플리케이션 실행

// 헬퍼 함수
string HashPassword(string password)
{
    using var sha256 = SHA256.Create();
    var bytes = Encoding.UTF8.GetBytes(password);
    var hash = sha256.ComputeHash(bytes);
    return Convert.ToBase64String(hash);
}

// DTO 클래스
record LoginRequest(string UserName, string Password);
record LogoutRequest(int UserId);
record RegisterRequest(string UserName, string Password, string? Email);
record ChangePasswordRequest(int UserId, string CurrentPassword, string NewPassword);
record CreateChatRoomRequest(string RoomName, bool IsGroup, int OwnerUserId, List<int> ParticipantIds);
record SendMessageRequest(int ChatRoomId, int SenderUserId, string? MessageType, string Content);