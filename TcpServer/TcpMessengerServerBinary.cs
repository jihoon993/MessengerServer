using System.Net;
using System.Net.Sockets;
using System.Collections.Concurrent;
using MessengerServer.Models;
using MessengerServer.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using System.Security.Cryptography;
using System.Text;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Processing;
using SixLabors.ImageSharp.Formats.Jpeg;

namespace MessengerServer.TcpServer
{
    public class TcpMessengerServerBinary
    {
        private TcpListener? _listener;
        private readonly ConcurrentDictionary<int, ClientSession> _sessions = new();
        private readonly IServiceProvider _serviceProvider;
        private readonly ImageUploadSessionManager _uploadSessionManager;
        private bool _isRunning;
        private const bool ENABLE_HEX_DUMP = false; // 성능을 위해 기본적으로 비활성화

        public TcpMessengerServerBinary(IServiceProvider serviceProvider)
        {
            _serviceProvider = serviceProvider;
            _uploadSessionManager = new ImageUploadSessionManager();
        }

        public async Task StartAsync(string ipAddress, int port)
        {
            _listener = new TcpListener(IPAddress.Parse(ipAddress), port);
            _listener.Start();
            _isRunning = true;

            Console.WriteLine("========================================");
            Console.WriteLine("TCP 메신저 서버 시작됨 (Pure Binary Protocol + ClientSession)");
            Console.WriteLine("========================================");
            Console.WriteLine($"수신 대기: {ipAddress}:{port}");
            Console.WriteLine($"최대 패킷 크기: {PacketProtocol.MAX_PACKET_SIZE / 1024}KB");
            Console.WriteLine($"Magic Number: 0x{PacketProtocol.MAGIC_NUMBER:X8}");
            Console.WriteLine($"HEX Dump: {(ENABLE_HEX_DUMP ? "활성화" : "비활성화")}");
            Console.WriteLine("========================================");
            Console.WriteLine("서버 실행 중... (종료: Ctrl+C)");
            Console.WriteLine();

            while (_isRunning)
            {
                try
                {
                    var client = await _listener.AcceptTcpClientAsync();
                    _ = HandleNewClientAsync(client);
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"[ERROR] 클라이언트 수락 오류: {ex.Message}");
                }
            }
        }

        /// <summary>
        /// 새 클라이언트 연결 처리
        /// </summary>
        private async Task HandleNewClientAsync(TcpClient client)
        {
            var session = new ClientSession(client);
            Console.WriteLine($"[CONNECT] 클라이언트 연결: {session.EndPoint}");

            // 이벤트 핸들러 등록
            session.OnPacketReceived += async (packet) => await HandlePacketAsync(session, packet);
            session.OnDisconnected += async () => await HandleDisconnectAsync(session);

            // 세션 시작 (수신/송신 루프)
            session.Start();
        }

        /// <summary>
        /// 패킷 처리
        /// </summary>
        private async Task HandlePacketAsync(ClientSession session, BinaryPacket packet)
        {
            try
            {
                Console.WriteLine($"[RECV] {session.EndPoint}: Command={packet.CommandId}, Size={packet.TotalLength} bytes");

                if (ENABLE_HEX_DUMP)
                {
                    LogPacketData("RECV", packet.Serialize(), packet);
                }

                var (responsePacket, userId) = await ProcessPacketAsync(packet, session.UserId);
                
                // UserId 업데이트 (로그인 성공 시)
                if (userId.HasValue && !session.UserId.HasValue)
                {
                    session.UserId = userId.Value;
                    _sessions[userId.Value] = session;
                    Console.WriteLine($"[LOGIN] 세션 등록: UserId={userId.Value}, EndPoint={session.EndPoint}");
                }
                else if (userId == null && session.UserId.HasValue)
                {
                    // 로그아웃
                    _sessions.TryRemove(session.UserId.Value, out _);
                    session.UserId = null;
                }

                // 응답 전송 (큐에 추가)
                await session.SendAsync(responsePacket);

                Console.WriteLine($"[SEND] {session.EndPoint}: Command={responsePacket.CommandId}, Size={responsePacket.TotalLength} bytes");

                if (ENABLE_HEX_DUMP)
                {
                    LogPacketData("SEND", responsePacket.Serialize(), responsePacket);
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[ERROR] 패킷 처리 오류 ({session.EndPoint}): {ex.Message}");
            }
        }

        /// <summary>
        /// 연결 해제 처리
        /// </summary>
        private async Task HandleDisconnectAsync(ClientSession session)
        {
            if (session.UserId.HasValue)
            {
                _sessions.TryRemove(session.UserId.Value, out _);
                await UpdateUserStatusAsync(session.UserId.Value, "Offline");
                Console.WriteLine($"[DISCONNECT] 사용자 {session.UserId} 연결 해제: {session.EndPoint}");
            }
            else
            {
                Console.WriteLine($"[DISCONNECT] 클라이언트 연결 해제: {session.EndPoint}");
            }
        }

        /// <summary>
        /// 브로드캐스트 (여러 사용자에게 동시 전송)
        /// Producer 역할 - 각 세션의 큐에 패킷 추가
        /// </summary>
        private async Task BroadcastAsync(IEnumerable<int> targetUserIds, BinaryPacket packet, int? excludeUserId = null)
        {
            var tasks = new List<Task>();

            foreach (var userId in targetUserIds)
            {
                if (excludeUserId.HasValue && userId == excludeUserId.Value)
                {
                    continue;
                }

                if (_sessions.TryGetValue(userId, out var session))
                {
                    tasks.Add(session.SendAsync(packet));
                }
            }

            await Task.WhenAll(tasks);
            Console.WriteLine($"[BROADCAST] {tasks.Count}명에게 전송 완료: Command={packet.CommandId}");
        }

        /// <summary>
        /// 패킷 데이터를 16진수로 로그에 출력
        /// </summary>
        private void LogPacketData(string direction, byte[] packetBytes, BinaryPacket packet)
        {
            const int MAX_DISPLAY_SIZE = 256;
            int displaySize = Math.Min(packetBytes.Length, MAX_DISPLAY_SIZE);
            
            Console.ForegroundColor = direction == "RECV" ? ConsoleColor.Cyan : ConsoleColor.Green;
            Console.WriteLine($"  ┌─ [{direction}] Packet Dump ({packetBytes.Length} bytes) " + (packetBytes.Length > MAX_DISPLAY_SIZE ? $"(showing first {MAX_DISPLAY_SIZE})" : ""));
            Console.ResetColor();
            
            Console.ForegroundColor = ConsoleColor.Yellow;
            Console.WriteLine($"  │ Magic: 0x{packet.Magic:X8}, TotalLen: {packet.TotalLength}, CommandId: {packet.CommandId} ({(ushort)packet.CommandId}), DataLen: {packet.DataLength}");
            Console.ResetColor();
            
            for (int i = 0; i < displaySize; i += 16)
            {
                Console.Write($"  │ {i:X4}: ");
                
                for (int j = 0; j < 16; j++)
                {
                    if (i + j < displaySize)
                    {
                        byte b = packetBytes[i + j];
                        
                        if (i + j < 14)
                        {
                            Console.ForegroundColor = ConsoleColor.DarkGray;
                        }
                        else
                        {
                            Console.ForegroundColor = ConsoleColor.White;
                        }
                        
                        Console.Write($"{b:X2} ");
                        Console.ResetColor();
                    }
                    else
                    {
                        Console.Write("   ");
                    }
                    
                    if (j == 7)
                    {
                        Console.Write(" ");
                    }
                }
                
                Console.Write(" | ");
                
                for (int j = 0; j < 16 && i + j < displaySize; j++)
                {
                    byte b = packetBytes[i + j];
                    char c = (b >= 32 && b <= 126) ? (char)b : '.';
                    
                    if (i + j < 14)
                    {
                        Console.ForegroundColor = ConsoleColor.DarkGray;
                    }
                    else
                    {
                        Console.ForegroundColor = ConsoleColor.White;
                    }
                    
                    Console.Write(c);
                    Console.ResetColor();
                }
                
                Console.WriteLine();
            }
            
            if (packetBytes.Length > MAX_DISPLAY_SIZE)
            {
                Console.ForegroundColor = ConsoleColor.DarkYellow;
                Console.WriteLine($"  │ ... ({packetBytes.Length - MAX_DISPLAY_SIZE} bytes omitted)");
                Console.ResetColor();
            }
            
            Console.ForegroundColor = direction == "RECV" ? ConsoleColor.Cyan : ConsoleColor.Green;
            Console.WriteLine($"  └─────────────────────────────────────────────────────────────────");
            Console.ResetColor();
        }

        private async Task<(BinaryPacket response, int? userId)> ProcessPacketAsync(BinaryPacket packet, int? currentUserId)
        {
            try
            {
                switch (packet.CommandId)
                {
                    case PacketProtocol.CommandId.LOGIN:
                        return await HandleLoginAsync(packet, currentUserId);
                    
                    case PacketProtocol.CommandId.LOGOUT:
                        return await HandleLogoutAsync(currentUserId);
                    
                    case PacketProtocol.CommandId.REGISTER:
                        return await HandleRegisterAsync(packet);
                    
                    case PacketProtocol.CommandId.CHANGE_PASSWORD:
                        return (await HandleChangePasswordAsync(packet), currentUserId);
                    
                    case PacketProtocol.CommandId.CHECK_USERNAME:
                        return (await HandleCheckUsernameAsync(packet), currentUserId);
                    
                    case PacketProtocol.CommandId.SEARCH_USERS:
                        return (await HandleSearchUsersAsync(packet), currentUserId);
                    
                    case PacketProtocol.CommandId.GET_CHATROOMS:
                        return (await HandleGetChatRoomsAsync(packet), currentUserId);
                    
                    case PacketProtocol.CommandId.CREATE_CHATROOM:
                        return (await HandleCreateChatRoomAsync(packet), currentUserId);
                    
                    case PacketProtocol.CommandId.DELETE_CHATROOM:
                        return (await HandleDeleteChatRoomAsync(packet, currentUserId), currentUserId);
                        
                    case PacketProtocol.CommandId.LEAVE_CHATROOM:
                        return (await HandleLeaveChatRoomAsync(packet), currentUserId);
                        
                    case PacketProtocol.CommandId.INVITE_USERS:
                        return await HandleInviteUsersAsync(packet, currentUserId);
                        
                    case PacketProtocol.CommandId.GET_MESSAGES:
                        return (await HandleGetMessagesAsync(packet), currentUserId);
                        
                    case PacketProtocol.CommandId.SEND_MESSAGE:
                        return (await HandleSendMessageAsync(packet), currentUserId);
                        
                    case PacketProtocol.CommandId.SEND_IMAGE:
                        return (await HandleSendImageAsync(packet, currentUserId), currentUserId);
                        
                    case PacketProtocol.CommandId.DOWNLOAD_IMAGE:
                        return (await HandleDownloadImageAsync(packet, currentUserId), currentUserId);
                        
                    case PacketProtocol.CommandId.GET_IMAGE:
                        return (await HandleGetImageAsync(packet), currentUserId);
                        
                    case PacketProtocol.CommandId.SEND_IMAGE_START:
                        return (await HandleSendImageStartAsync(packet, currentUserId), currentUserId);
                        
                    case PacketProtocol.CommandId.SEND_IMAGE_CHUNK:
                        return (await HandleSendImageChunkAsync(packet, currentUserId), currentUserId);
                        
                    case PacketProtocol.CommandId.SEND_IMAGE_COMPLETE:
                        return (await HandleSendImageCompleteAsync(packet, currentUserId), currentUserId);
                        
                    case PacketProtocol.CommandId.SEND_IMAGE_CANCEL:
                        return (await HandleSendImageCancelAsync(packet, currentUserId), currentUserId);
                        
                    case PacketProtocol.CommandId.DOWNLOAD_IMAGE_START:
                        return (await HandleDownloadImageStartAsync(packet, currentUserId), currentUserId);
                        
                    case PacketProtocol.CommandId.DOWNLOAD_IMAGE_CHUNK:
                        return (await HandleDownloadImageChunkAsync(packet, currentUserId), currentUserId);
                        
                    case PacketProtocol.CommandId.PING:
                        return (CreateResponse(PacketProtocol.CommandId.PONG, PacketEncoder.EncodeResponse(true, "PONG")), currentUserId);
                        
                    default:
                        return (CreateErrorResponse($"알 수 없는 명령: {packet.CommandId}"), currentUserId);
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[ERROR] 패킷 처리 오류: {ex.Message}");
                return (CreateErrorResponse($"서버 오류: {ex.Message}"), currentUserId);
            }
        }

        private async Task<(BinaryPacket response, int? userId)> HandleLoginAsync(BinaryPacket packet, int? currentUserId)
        {
            using var scope = _serviceProvider.CreateScope();
            var userRepository = scope.ServiceProvider.GetRequiredService<IUserRepository>();

            var (userName, password) = PacketDecoder.DecodeLogin(packet.Data);

            if (string.IsNullOrEmpty(userName) || string.IsNullOrEmpty(password))
            {
                return (CreateResponse(PacketProtocol.CommandId.LOGIN, 
                    PacketEncoder.EncodeLoginResponse(false, "아이디와 비밀번호를 입력하세요.", 0, "", "")), currentUserId);
            }

            var user = await userRepository.GetByUserNameAsync(userName);
            if (user == null)
            {
                return (CreateResponse(PacketProtocol.CommandId.LOGIN, 
                    PacketEncoder.EncodeLoginResponse(false, "존재하지 않는 아이디입니다.", 0, "", "")), currentUserId);
            }

            if (user.UserPasswordHash != HashPassword(password))
            {
                return (CreateResponse(PacketProtocol.CommandId.LOGIN, 
                    PacketEncoder.EncodeLoginResponse(false, "비밀번호가 일치하지 않습니다.", 0, "", "")), currentUserId);
            }

            await userRepository.UpdateLastLoginAsync(user.UserId);
            await userRepository.UpdateUserStatusAsync(user.UserId, "Online");

            Console.WriteLine($"[LOGIN] 로그인 성공: {user.UserName} (ID: {user.UserId})");

            return (CreateResponse(PacketProtocol.CommandId.LOGIN, 
                PacketEncoder.EncodeLoginResponse(true, "로그인 성공", user.UserId, user.UserName, user.UserEmail)), user.UserId);
        }

        private async Task<(BinaryPacket response, int? userId)> HandleLogoutAsync(int? currentUserId)
        {
            if (!currentUserId.HasValue)
            {
                return (CreateResponse(PacketProtocol.CommandId.LOGOUT, 
                    PacketEncoder.EncodeResponse(false, "로그인되어 있지 않습니다.")), currentUserId);
            }

            using var scope = _serviceProvider.CreateScope();
            var userRepository = scope.ServiceProvider.GetRequiredService<IUserRepository>();

            await userRepository.UpdateUserStatusAsync(currentUserId.Value, "Offline");

            Console.WriteLine($"[LOGOUT] 로그아웃: UserId {currentUserId}");

            return (CreateResponse(PacketProtocol.CommandId.LOGOUT, 
                PacketEncoder.EncodeResponse(true, "로그아웃 성공")), null);
        }

        private async Task<(BinaryPacket response, int? userId)> HandleRegisterAsync(BinaryPacket packet)
        {
            using var scope = _serviceProvider.CreateScope();
            var userRepository = scope.ServiceProvider.GetRequiredService<IUserRepository>();

            var (userName, password, email) = PacketDecoder.DecodeRegister(packet.Data);

            if (string.IsNullOrEmpty(userName) || string.IsNullOrEmpty(password))
            {
                return (CreateResponse(PacketProtocol.CommandId.REGISTER, 
                    PacketEncoder.EncodeRegisterResponse(false, "아이디와 비밀번호를 입력하세요.", 0, "", "")), null);
            }

            var existingUser = await userRepository.GetByUserNameAsync(userName);
            if (existingUser != null)
            {
                return (CreateResponse(PacketProtocol.CommandId.REGISTER, 
                    PacketEncoder.EncodeRegisterResponse(false, "이미 존재하는 사용자 이름입니다.", 0, "", "")), null);
            }

            var newUser = await userRepository.AddAsync(new User
            {
                UserName = userName,
                UserEmail = email,
                UserPasswordHash = HashPassword(password),
                CreatedAt = DateTime.Now,
                Status = "Offline"
            });

            // 자동 로그인을 위해 Online 상태로 변경
            await userRepository.UpdateUserStatusAsync(newUser.UserId, "Online");
            await userRepository.UpdateLastLoginAsync(newUser.UserId);

            Console.WriteLine($"[REGISTER] 회원가입 완료 (자동 로그인): {newUser.UserName} (ID: {newUser.UserId})");

            return (CreateResponse(PacketProtocol.CommandId.REGISTER, 
                PacketEncoder.EncodeRegisterResponse(true, "회원가입 성공", newUser.UserId, newUser.UserName, newUser.UserEmail ?? "")), newUser.UserId);
        }

        private async Task<BinaryPacket> HandleChangePasswordAsync(BinaryPacket packet)
        {
            using var scope = _serviceProvider.CreateScope();
            var userRepository = scope.ServiceProvider.GetRequiredService<IUserRepository>();

            var (userId, currentPassword, newPassword) = PacketDecoder.DecodeChangePassword(packet.Data);

            var user = await userRepository.GetByIdAsync(userId);
            if (user == null)
            {
                return CreateResponse(PacketProtocol.CommandId.CHANGE_PASSWORD, 
                    PacketEncoder.EncodeResponse(false, "사용자를 찾을 수 없습니다."));
            }

            if (user.UserPasswordHash != HashPassword(currentPassword))
            {
                return CreateResponse(PacketProtocol.CommandId.CHANGE_PASSWORD, 
                    PacketEncoder.EncodeResponse(false, "현재 비밀번호가 일치하지 않습니다."));
            }

            await userRepository.UpdatePasswordAsync(userId, HashPassword(newPassword));
            Console.WriteLine($"[PASSWORD] 비밀번호 변경 완료: {user.UserName} (ID: {user.UserId})");

            return CreateResponse(PacketProtocol.CommandId.CHANGE_PASSWORD, 
                PacketEncoder.EncodeResponse(true, "비밀번호가 변경되었습니다."));
        }

        private async Task<BinaryPacket> HandleCheckUsernameAsync(BinaryPacket packet)
        {
            using var scope = _serviceProvider.CreateScope();
            var userRepository = scope.ServiceProvider.GetRequiredService<IUserRepository>();

            string userName = PacketDecoder.DecodeCheckUsername(packet.Data);

            if (string.IsNullOrEmpty(userName))
            {
                return CreateResponse(PacketProtocol.CommandId.CHECK_USERNAME, 
                    PacketEncoder.EncodeCheckUsernameResponse(false, "사용자 이름을 입력하세요.", false));
            }

            var existingUser = await userRepository.GetByUserNameAsync(userName);
            bool available = existingUser == null;

            Console.WriteLine($"[CHECK] 아이디 {(available ? "사용 가능" : "중복")}: {userName}");

            return CreateResponse(PacketProtocol.CommandId.CHECK_USERNAME, 
                PacketEncoder.EncodeCheckUsernameResponse(true, available ? "사용 가능한 아이디입니다." : "이미 사용 중인 아이디입니다.", available));
        }

        private async Task<BinaryPacket> HandleSearchUsersAsync(BinaryPacket packet)
        {
            using var scope = _serviceProvider.CreateScope();
            var userRepository = scope.ServiceProvider.GetRequiredService<IUserRepository>();

            string searchTerm = PacketDecoder.DecodeSearchUsers(packet.Data);
            var allUsers = await userRepository.GetAllAsync();
            var filtered = allUsers.Where(u => u.UserName.Contains(searchTerm, StringComparison.OrdinalIgnoreCase)).ToList();

            var userList = filtered.Select(u => (u.UserId, u.UserName, u.UserEmail ?? "", u.Status ?? "Offline")).ToList();
            
            Console.WriteLine($"[SEARCH] 사용자 검색: '{searchTerm}', {userList.Count}명 발견");

            return CreateResponse(PacketProtocol.CommandId.SEARCH_USERS, 
                PacketEncoder.EncodeSearchUsersResponse(true, "조회 성공", userList));
        }

        private async Task<BinaryPacket> HandleGetChatRoomsAsync(BinaryPacket packet)
        {
            using var scope = _serviceProvider.CreateScope();
            var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var chatRoomRepository = scope.ServiceProvider.GetRequiredService<IChatRoomRepository>();

            int userId = PacketDecoder.DecodeGetChatRooms(packet.Data);

            var chatRooms = await chatRoomRepository.GetUserChatRoomsAsync(userId);
            var chatRoomList = new List<(int, string, bool, int, DateTime, List<(int, string, string, string)>, (int, string, DateTime, string)?)>();

            foreach (var room in chatRooms)
            {
                // 참여자 전체 정보 조회
                var participantsData = await context.ChatRoomParticipants
                    .Where(p => p.ChatRoomId == room.ChatRoomId)
                    .Include(p => p.User)
                    .ToListAsync();

                var participants = participantsData.Select(p => (
                    p.UserId,
                    p.User!.UserName,
                    p.User.UserEmail ?? "",
                    p.User.Status ?? "Offline"
                )).ToList();

                // LastMessage 조회
                var lastMessage = await context.Messages
                    .Where(m => m.ChatRoomId == room.ChatRoomId)
                    .OrderByDescending(m => m.SentAt)
                    .Include(m => m.Sender)
                    .FirstOrDefaultAsync();

                (int, string, DateTime, string)? lastMsgTuple = null;
                if (lastMessage != null)
                {
                    lastMsgTuple = (lastMessage.MessageId, lastMessage.Content ?? "", lastMessage.SentAt, lastMessage.Sender!.UserName);
                }

                chatRoomList.Add((room.ChatRoomId, room.RoomName, room.IsGroup, room.OwnerUserId, room.CreatedAt, participants, lastMsgTuple));
            }

            Console.WriteLine($"[CHATROOM] 채팅방 목록 조회: UserId {userId}, {chatRoomList.Count}개");

            return CreateResponse(PacketProtocol.CommandId.GET_CHATROOMS,
                PacketEncoder.EncodeGetChatRoomsResponse(true, "조회 성공", chatRoomList));
        }

        private async Task<BinaryPacket> HandleCreateChatRoomAsync(BinaryPacket packet)
        {
            using var scope = _serviceProvider.CreateScope();
            var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var chatRoomRepository = scope.ServiceProvider.GetRequiredService<IChatRoomRepository>();

            var (roomName, isGroup, ownerUserId, participantIds) = PacketDecoder.DecodeCreateChatRoom(packet.Data);

            var chatRoom = new ChatRoom
            {
                RoomName = roomName,
                IsGroup = isGroup,
                OwnerUserId = ownerUserId,
                CreatedAt = DateTime.Now
            };

            var created = await chatRoomRepository.AddAsync(chatRoom);

            foreach (var participantId in participantIds)
            {
                context.ChatRoomParticipants.Add(new ChatRoomParticipant
                {
                    ChatRoomId = created.ChatRoomId,
                    UserId = participantId,
                    JoinedAt = DateTime.Now
                });
            }
            await context.SaveChangesAsync();

            Console.WriteLine($"[CHATROOM] 채팅방 생성: {chatRoom.RoomName} (ID: {chatRoom.ChatRoomId})");

            // 참여자 정보 조회 (브로드캐스트용)
            var participantsData = await context.ChatRoomParticipants
                .Where(p => p.ChatRoomId == created.ChatRoomId)
                .Include(p => p.User)
                .ToListAsync();

            var participants = participantsData.Select(p => (
                p.UserId,
                p.User!.UserName,
                p.User.UserEmail ?? "",
                p.User.Status ?? "Offline"
            )).ToList();

            // 브로드캐스트: 참여자들에게 채팅방 생성 알림 전송
            await BroadcastChatRoomCreatedAsync(
                participantIds.ToList(), 
                created.ChatRoomId, 
                created.RoomName, 
                created.IsGroup, 
                created.OwnerUserId, 
                created.CreatedAt, 
                participants);

            var writer = new BinaryDataWriter();
            writer.WriteBool(true);
            writer.WriteString("채팅방 생성 성공");
            writer.WriteInt32(created.ChatRoomId);
            writer.WriteString(created.RoomName);
            writer.WriteBool(created.IsGroup);
            writer.WriteInt32(chatRoom.OwnerUserId);
            writer.WriteDateTime(chatRoom.CreatedAt);

            return CreateResponse(PacketProtocol.CommandId.CREATE_CHATROOM, writer.ToArray());
        }

        private async Task<BinaryPacket> HandleDeleteChatRoomAsync(BinaryPacket packet, int? currentUserId)
        {
            using var scope = _serviceProvider.CreateScope();
            var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var chatRoomRepository = scope.ServiceProvider.GetRequiredService<IChatRoomRepository>();

            int chatRoomId = PacketDecoder.DecodeDeleteChatRoom(packet.Data);

            if (!currentUserId.HasValue)
            {
                return CreateResponse(PacketProtocol.CommandId.DELETE_CHATROOM, 
                    PacketEncoder.EncodeResponse(false, "로그인이 필요합니다."));
            }

            var chatRoom = await chatRoomRepository.GetByIdAsync(chatRoomId);
            if (chatRoom == null)
            {
                return CreateResponse(PacketProtocol.CommandId.DELETE_CHATROOM, 
                    PacketEncoder.EncodeResponse(false, "존재하지 않는 채팅방입니다."));
            }

            if (chatRoom.OwnerUserId != currentUserId.Value)
            {
                return CreateResponse(PacketProtocol.CommandId.DELETE_CHATROOM, 
                    PacketEncoder.EncodeResponse(false, "채팅방 삭제 권한이 없습니다."));
            }

            var participantIds = await context.ChatRoomParticipants
                .Where(p => p.ChatRoomId == chatRoomId)
                .Select(p => p.UserId)
                .ToListAsync();

            // 데이터 삭제
            var messageIds = await context.Messages.Where(m => m.ChatRoomId == chatRoomId).Select(m => m.MessageId).ToListAsync();
            if (messageIds.Any())
            {
                var images = await context.Images.Where(i => messageIds.Contains(i.MessageId)).ToListAsync();
                context.Images.RemoveRange(images);
            }

            var messages = await context.Messages.Where(m => m.ChatRoomId == chatRoomId).ToListAsync();
            context.Messages.RemoveRange(messages);

            var participants = await context.ChatRoomParticipants.Where(p => p.ChatRoomId == chatRoomId).ToListAsync();
            context.ChatRoomParticipants.RemoveRange(participants);

            await chatRoomRepository.DeleteAsync(chatRoomId);
            await context.SaveChangesAsync();

            Console.WriteLine($"[CHATROOM] 채팅방 삭제 완료: {chatRoom.RoomName} (ID: {chatRoomId})");

            // 브로드캐스트
            await BroadcastChatRoomDeletedAsync(participantIds, chatRoomId, chatRoom.RoomName);

            return CreateResponse(PacketProtocol.CommandId.DELETE_CHATROOM, 
                PacketEncoder.EncodeResponse(true, "채팅방이 삭제되었습니다."));
        }

        private async Task<BinaryPacket> HandleLeaveChatRoomAsync(BinaryPacket packet)
        {
            using var scope = _serviceProvider.CreateScope();
            var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var userRepository = scope.ServiceProvider.GetRequiredService<IUserRepository>();

            var (chatRoomId, userId) = PacketDecoder.DecodeLeaveChatRoom(packet.Data);

            var chatRoom = await context.ChatRooms.FindAsync(chatRoomId);
            if (chatRoom == null)
            {
                return CreateResponse(PacketProtocol.CommandId.LEAVE_CHATROOM, 
                    PacketEncoder.EncodeResponse(false, "존재하지 않는 채팅방입니다."));
            }

            var participant = await context.ChatRoomParticipants
                .FirstOrDefaultAsync(p => p.ChatRoomId == chatRoomId && p.UserId == userId);

            if (participant == null)
            {
                return CreateResponse(PacketProtocol.CommandId.LEAVE_CHATROOM, 
                    PacketEncoder.EncodeResponse(false, "채팅방 참여자가 아닙니다."));
            }

            // 퇴장 전 참여자 목록 조회 (브로드캐스트용)
            var participantIds = await context.ChatRoomParticipants
                .Where(p => p.ChatRoomId == chatRoomId)
                .Select(p => p.UserId)
                .ToListAsync();

            // 퇴장하는 사용자 정보 조회
            var leavingUser = await userRepository.GetByIdAsync(userId);
            string leavingUserName = leavingUser?.UserName ?? "Unknown";

            context.ChatRoomParticipants.Remove(participant);

            var remainingParticipants = await context.ChatRoomParticipants
                .Where(p => p.ChatRoomId == chatRoomId && p.UserId != userId)
                .ToListAsync();

            bool chatRoomDeleted = false;
            int? newOwnerId = null;

            if (chatRoom.OwnerUserId == userId)
            {
                if (remainingParticipants.Count > 0)
                {
                    newOwnerId = remainingParticipants[0].UserId;
                    chatRoom.OwnerUserId = newOwnerId.Value;
                }
                else
                {
                    context.ChatRooms.Remove(chatRoom);
                    chatRoomDeleted = true;
                }
            }

            await context.SaveChangesAsync();

            Console.WriteLine($"[CHATROOM] 채팅방 퇴장: UserId {userId}, ChatRoom {chatRoomId}");

            // 브로드캐스트: 채팅방에 남아있는 모든 참여자들에게 알림 전송
            if (!chatRoomDeleted && remainingParticipants.Count > 0)
            {
                var remainingUserIds = remainingParticipants.Select(p => p.UserId).ToList();
                await BroadcastUserLeftChatRoomAsync(remainingUserIds, chatRoomId, userId, newOwnerId);
            }

            return CreateResponse(PacketProtocol.CommandId.LEAVE_CHATROOM, 
                PacketEncoder.EncodeResponse(true, "채팅방에서 퇴장했습니다."));
        }

        private async Task<(BinaryPacket response, int? userId)> HandleInviteUsersAsync(BinaryPacket packet, int? currentUserId)
        {
            if (!currentUserId.HasValue)
            {
                return (CreateResponse(PacketProtocol.CommandId.INVITE_USERS, 
                    PacketEncoder.EncodeResponse(false, "로그인이 필요합니다.")), currentUserId);
            }

            using var scope = _serviceProvider.CreateScope();
            var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var userRepository = scope.ServiceProvider.GetRequiredService<IUserRepository>();

            var (chatRoomId, userIds) = PacketDecoder.DecodeInviteUsers(packet.Data);

            var chatRoom = await context.ChatRooms.FindAsync(chatRoomId);
            if (chatRoom == null)
            {
                return (CreateResponse(PacketProtocol.CommandId.INVITE_USERS, 
                    PacketEncoder.EncodeResponse(false, "존재하지 않는 채팅방입니다.")), currentUserId);
            }

            var inviter = await userRepository.GetByIdAsync(currentUserId.Value);
            if (inviter == null)
            {
                return (CreateResponse(PacketProtocol.CommandId.INVITE_USERS, 
                    PacketEncoder.EncodeResponse(false, "초대자 정보를 찾을 수 없습니다.")), currentUserId);
            }

            var addedUserIds = new List<int>();

            foreach (var userId in userIds)
            {
                var existingParticipant = await context.ChatRoomParticipants
                    .FirstOrDefaultAsync(p => p.ChatRoomId == chatRoomId && p.UserId == userId);

                if (existingParticipant == null)
                {
                    context.ChatRoomParticipants.Add(new ChatRoomParticipant
                    {
                        ChatRoomId = chatRoomId,
                        UserId = userId,
                        JoinedAt = DateTime.Now
                    });
                    addedUserIds.Add(userId);
                }
            } 

            await context.SaveChangesAsync();

            var allParticipantIds = await context.ChatRoomParticipants
            .Where(p => p.ChatRoomId == chatRoomId)
            .Select(p => p.UserId)
            .ToListAsync();

            Console.WriteLine($"[CHATROOM] 사용자 초대: {addedUserIds.Count}명 -> ChatRoom {chatRoomId}");

            // 브로드캐스트: 초대된 사용자들에게 알림 전송
            await BroadcastUserInvitedAsync(allParticipantIds, chatRoomId, chatRoom.RoomName, addedUserIds, currentUserId.Value, inviter.UserName);

            return (CreateResponse(PacketProtocol.CommandId.INVITE_USERS, 
                PacketEncoder.EncodeResponse(true, $"{addedUserIds.Count}명의 사용자를 초대했습니다.")), currentUserId);
        }

        private async Task BroadcastUserInvitedAsync(List<int> participantIds,int chatRoomId, string roomName, List<int> invitedUserIds, int invitedByUserId, string invitedByUserName)
        {
            byte[] data = PacketEncoder.EncodeUserInvited(chatRoomId, roomName, invitedUserIds, invitedByUserId, invitedByUserName);
            var packet = CreateResponse(PacketProtocol.CommandId.USER_INVITED, data);

            await BroadcastAsync(participantIds, packet);
            Console.WriteLine($"[CHATROOM] 사용자 초대 알림 브로드캐스트 완료: {invitedUserIds.Count}명");
        }

        private async Task BroadcastChatRoomCreatedAsync(
            List<int> participantIds, 
            int chatRoomId, 
            string roomName, 
            bool isGroup, 
            int ownerUserId, 
            DateTime createdAt, 
            List<(int UserId, string UserName, string Email, string Status)> participants)
        {
            byte[] data = PacketEncoder.EncodeChatRoomCreated(
                chatRoomId, 
                roomName, 
                isGroup, 
                ownerUserId, 
                createdAt, 
                participants);
            
            var packet = CreateResponse(PacketProtocol.CommandId.CHATROOM_CREATED, data);

            await BroadcastAsync(participantIds, packet);
            Console.WriteLine($"[CHATROOM] 채팅방 생성 알림 브로드캐스트 완료: {participantIds.Count}명");
        }

        private async Task BroadcastUserLeftChatRoomAsync(
            List<int> participantIds,
            int chatRoomId,
            int userId,
            int? newOwnerId)
        {
            byte[] data = PacketEncoder.EncodeUserLeftChatRoom(chatRoomId, userId, newOwnerId);
            var packet = CreateResponse(PacketProtocol.CommandId.USER_LEFT_CHATROOM, data);

            await BroadcastAsync(participantIds, packet);
            Console.WriteLine($"[CHATROOM] 사용자 퇴장 알림 브로드캐스트 완료: {participantIds.Count}명에게 전송 (퇴장: UserId={userId})");
        }

        private async Task<BinaryPacket> HandleGetMessagesAsync(BinaryPacket packet)
        {
            using var scope = _serviceProvider.CreateScope();
            var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

            int chatRoomId = PacketDecoder.DecodeGetMessages(packet.Data);

            var messages = await context.Messages
                .Where(m => m.ChatRoomId == chatRoomId)
                .Include(m => m.Sender)
                .OrderBy(m => m.SentAt)
                .ToListAsync();

            var messageList = new List<(int, int, int, string, string, string, DateTime, bool, (int, string, long, string, byte[])?)>();

            foreach (var msg in messages)
            {
                // 이미지 전체 정보 조회
                (int, string, long, string, byte[])? imageInfo = null;
                if (msg.MessageType == "Image")
                {
                    var image = await context.Images.FirstOrDefaultAsync(i => i.MessageId == msg.MessageId);
                    if (image != null && File.Exists(image.FilePath))
                    {
                        byte[] imageData = await File.ReadAllBytesAsync(image.FilePath);
                        byte[] thumbnailData = await CreateThumbnailBytesAsync(imageData, image.ContentType);
                        
                        imageInfo = (image.ImageId, image.FileName, image.FileSize, image.ContentType, thumbnailData);
                    }
                }

                messageList.Add((
                    msg.MessageId,
                    msg.ChatRoomId,
                    msg.SenderUserId,
                    msg.Sender?.UserName ?? "Unknown",
                    msg.MessageType ?? "Text",
                    msg.Content ?? "",
                    msg.SentAt,
                    msg.IsRead,
                    imageInfo
                ));
            }

            Console.WriteLine($"[MESSAGE] 메시지 조회: ChatRoom {chatRoomId}, {messageList.Count}개");

            return CreateResponse(PacketProtocol.CommandId.GET_MESSAGES,
                PacketEncoder.EncodeGetMessagesResponse(true, "조회 성공", messageList));
        }

        private async Task<BinaryPacket> HandleSendMessageAsync(BinaryPacket packet)
        {
            using var scope = _serviceProvider.CreateScope();
            var messageRepository = scope.ServiceProvider.GetRequiredService<IMessageRepository>();
            var userRepository = scope.ServiceProvider.GetRequiredService<IUserRepository>();

            var (chatRoomId, senderUserId, content) = PacketDecoder.DecodeSendMessage(packet.Data);

            if (string.IsNullOrWhiteSpace(content))
            {
                return CreateResponse(PacketProtocol.CommandId.SEND_MESSAGE, 
                    PacketEncoder.EncodeResponse(false, "메시지 내용이 비어있습니다."));
            }

            var sender = await userRepository.GetByIdAsync(senderUserId);
            if (sender == null)
            {
                return CreateResponse(PacketProtocol.CommandId.SEND_MESSAGE, 
                    PacketEncoder.EncodeResponse(false, "발신자를 찾을 수 없습니다."));
            }

            var message = new Message
            {
                ChatRoomId = chatRoomId,
                SenderUserId = senderUserId,
                MessageType = "Text",
                Content = content,
                SentAt = DateTime.Now,
                IsRead = false
            };

            var savedMessage = await messageRepository.AddAsync(message);
            Console.WriteLine($"[MESSAGE] 메시지 전송: ChatRoom {chatRoomId}, User {senderUserId}");

            // 브로드캐스트
            byte[] messageData = PacketEncoder.EncodeNewMessage(
                savedMessage.MessageId,
                savedMessage.ChatRoomId,
                savedMessage.SenderUserId,
                sender.UserName,
                "Text",
                savedMessage.Content,
                savedMessage.SentAt,
                savedMessage.IsRead
            );

            await BroadcastMessageAsync(chatRoomId, senderUserId, PacketProtocol.CommandId.NEW_MESSAGE, messageData);

            return CreateResponse(PacketProtocol.CommandId.SEND_MESSAGE, 
                PacketEncoder.EncodeSendMessageResponse(true, "메시지 전송 성공", savedMessage.MessageId, sender.UserName, savedMessage.SentAt));
        }

        private async Task<BinaryPacket> HandleSendImageAsync(BinaryPacket packet, int? currentUserId)
        {
            using var scope = _serviceProvider.CreateScope();
            var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var messageRepository = scope.ServiceProvider.GetRequiredService<IMessageRepository>();
            var userRepository = scope.ServiceProvider.GetRequiredService<IUserRepository>();

            try
            {
                var (chatRoomId, senderUserId, fileName, imageData, contentType) = PacketDecoder.DecodeSendImage(packet.Data);

                // 파일 크기 검증 (5MB)
                const int maxFileSize = 5 * 1024 * 1024;
                if (imageData.Length > maxFileSize)
                {
                    return CreateResponse(PacketProtocol.CommandId.SEND_IMAGE, 
                        PacketEncoder.EncodeResponse(false, "이미지 파일 크기는 5MB 이하만 가능합니다."));
                }

                var sender = await userRepository.GetByIdAsync(senderUserId);
                if (sender == null)
                {
                    return CreateResponse(PacketProtocol.CommandId.SEND_IMAGE, 
                        PacketEncoder.EncodeResponse(false, "발신자를 찾을 수 없습니다."));
                }

                // 이미지 저장
                var uploadDirectory = Path.Combine(Directory.GetCurrentDirectory(), "Uploads", "Images");
                if (!Directory.Exists(uploadDirectory))
                {
                    Directory.CreateDirectory(uploadDirectory);
                }

                var uniqueFileName = $"{Guid.NewGuid()}{Path.GetExtension(fileName)}";
                var filePath = Path.Combine(uploadDirectory, uniqueFileName);

                await File.WriteAllBytesAsync(filePath, imageData);

                // 메시지 생성
                var message = new Message
                {
                    ChatRoomId = chatRoomId,
                    SenderUserId = senderUserId,
                    MessageType = "Image",
                    Content = fileName,
                    SentAt = DateTime.Now,
                    IsRead = false
                };

                var savedMessage = await messageRepository.AddAsync(message);

                // 썸네일 생성
                byte[] thumbnailData = await CreateThumbnailBytesAsync(imageData, contentType);

                // 이미지 정보 저장
                var imageModel = new Models.Image
                {
                    MessageId = savedMessage.MessageId,
                    FileName = fileName,
                    FilePath = filePath,
                    FileSize = imageData.Length,
                    ContentType = contentType,
                    UploadedAt = DateTime.Now
                };

                context.Images.Add(imageModel);
                await context.SaveChangesAsync();

                Console.WriteLine($"[IMAGE] 이미지 저장 완료: ImageId {imageModel.ImageId}");

                // 브로드캐스트
                byte[] messageDataBytes = PacketEncoder.EncodeNewMessage(
                    savedMessage.MessageId,
                    savedMessage.ChatRoomId,
                    savedMessage.SenderUserId,
                    sender.UserName,
                    "Image",
                    fileName,
                    savedMessage.SentAt,
                    savedMessage.IsRead,
                    imageModel.ImageId,
                    fileName,
                    imageData.Length,
                    contentType,
                    thumbnailData
                );

                await BroadcastMessageAsync(chatRoomId, senderUserId, PacketProtocol.CommandId.NEW_MESSAGE, messageDataBytes);

                return CreateResponse(PacketProtocol.CommandId.SEND_IMAGE, 
                    PacketEncoder.EncodeSendImageResponse(true, "이미지 전송 성공", savedMessage.MessageId, sender.UserName, savedMessage.SentAt, thumbnailData));
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[ERROR] 이미지 전송 오류: {ex.Message}");
                return CreateResponse(PacketProtocol.CommandId.SEND_IMAGE, 
                    PacketEncoder.EncodeResponse(false, $"이미지 전송 중 오류 발생: {ex.Message}"));
            }
        }

        private async Task<BinaryPacket> HandleGetImageAsync(BinaryPacket packet)
        {
            using var scope = _serviceProvider.CreateScope();
            var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

            var (imageId, thumbnail) = PacketDecoder.DecodeGetImage(packet.Data);

            try
            {
                var image = await context.Images.FindAsync(imageId);
                if (image == null)
                {
                    return CreateResponse(PacketProtocol.CommandId.GET_IMAGE, 
                        PacketEncoder.EncodeResponse(false, "이미지를 찾을 수 없습니다."));
                }

                if (!File.Exists(image.FilePath))
                {
                    return CreateResponse(PacketProtocol.CommandId.GET_IMAGE, 
                        PacketEncoder.EncodeResponse(false, "이미지 파일이 존재하지 않습니다."));
                }

                byte[] imageData = await File.ReadAllBytesAsync(image.FilePath);

                if (thumbnail)
                {
                    imageData = await CreateThumbnailBytesAsync(imageData, image.ContentType);
                }

                var writer = new BinaryDataWriter();
                writer.WriteBool(true);
                writer.WriteString(thumbnail ? "썸네일 조회 성공" : "이미지 조회 성공");
                writer.WriteInt32(image.ImageId);
                writer.WriteString(image.FileName);
                writer.WriteString(image.ContentType);
                writer.WriteBytes(imageData);

                return CreateResponse(PacketProtocol.CommandId.GET_IMAGE, writer.ToArray());
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[ERROR] 이미지 조회 오류: {ex.Message}");
                return CreateResponse(PacketProtocol.CommandId.GET_IMAGE, 
                    PacketEncoder.EncodeResponse(false, $"이미지 조회 중 오류 발생: {ex.Message}"));
            }
        }

        /// <summary>
        /// MessageId 기반 이미지 다운로드 (원본만 반환)
        /// 500KB 이하 이미지만 지원 (하위 호환용)
        /// 큰 이미지는 DOWNLOAD_IMAGE_START/CHUNK 사용
        /// </summary>
        private async Task<BinaryPacket> HandleDownloadImageAsync(BinaryPacket packet, int? currentUserId)
        {
            using var scope = _serviceProvider.CreateScope();
            var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

            int messageId = PacketDecoder.DecodeDownloadImage(packet.Data);

            try
            {
                Console.WriteLine($"[DOWNLOAD_IMAGE] MessageId={messageId}, UserId={currentUserId}");

                // 1. 메시지 조회
                var message = await context.Messages
                    .Include(m => m.ChatRoom)
                    .FirstOrDefaultAsync(m => m.MessageId == messageId);

                if (message == null)
                {
                    Console.WriteLine($"[DOWNLOAD_IMAGE] 실패: 메시지를 찾을 수 없습니다. MessageId={messageId}");
                    return CreateResponse(PacketProtocol.CommandId.DOWNLOAD_IMAGE, 
                        PacketEncoder.EncodeResponse(false, "메시지를 찾을 수 없습니다."));
                }

                // 2. 이미지 메시지인지 확인
                if (message.MessageType != "Image")
                {
                    Console.WriteLine($"[DOWNLOAD_IMAGE] 실패: 이미지 메시지가 아닙니다. MessageType={message.MessageType}");
                    return CreateResponse(PacketProtocol.CommandId.DOWNLOAD_IMAGE, 
                        PacketEncoder.EncodeResponse(false, "이미지 메시지가 아닙니다."));
                }

                // 3. 권한 검증 (채팅방 참여자인지 확인)
                if (currentUserId.HasValue)
                {
                    var isParticipant = await context.ChatRoomParticipants
                        .AnyAsync(p => p.ChatRoomId == message.ChatRoomId && p.UserId == currentUserId.Value);

                    if (!isParticipant)
                    {
                        Console.WriteLine($"[DOWNLOAD_IMAGE] 실패: 권한 없음. UserId={currentUserId}, ChatRoomId={message.ChatRoomId}");
                        return CreateResponse(PacketProtocol.CommandId.DOWNLOAD_IMAGE, 
                            PacketEncoder.EncodeResponse(false, "권한이 없습니다."));
                    }
                }

                // 4. 이미지 정보 조회
                var image = await context.Images
                    .FirstOrDefaultAsync(i => i.MessageId == messageId);

                if (image == null)
                {
                    Console.WriteLine($"[DOWNLOAD_IMAGE] 실패: 이미지 정보를 찾을 수 없습니다. MessageId={messageId}");
                    return CreateResponse(PacketProtocol.CommandId.DOWNLOAD_IMAGE, 
                        PacketEncoder.EncodeResponse(false, "이미지 정보를 찾을 수 없습니다."));
                }

                // 5. 파일 존재 여부 확인
                if (!File.Exists(image.FilePath))
                {
                    Console.WriteLine($"[DOWNLOAD_IMAGE] 실패: 파일 없음. FilePath={image.FilePath}");
                    return CreateResponse(PacketProtocol.CommandId.DOWNLOAD_IMAGE, 
                        PacketEncoder.EncodeResponse(false, "이미지 파일이 존재하지 않습니다."));
                }

                // 6. 경로 조작 방지 (Path Traversal Attack)
                var uploadDirectory = Path.Combine(Directory.GetCurrentDirectory(), "Uploads", "Images");
                var fullFilePath = Path.GetFullPath(image.FilePath);
                var fullUploadPath = Path.GetFullPath(uploadDirectory);

                if (!fullFilePath.StartsWith(fullUploadPath, StringComparison.OrdinalIgnoreCase))
                {
                    Console.WriteLine($"[DOWNLOAD_IMAGE] 실패: 잘못된 경로. FilePath={image.FilePath}");
                    return CreateResponse(PacketProtocol.CommandId.DOWNLOAD_IMAGE, 
                        PacketEncoder.EncodeResponse(false, "잘못된 파일 경로입니다."));
                }

                // 7. 파일 크기 제한 확인 (400KB - 패킷 제한)
                const int maxDownloadSize = 400 * 1024;
                if (image.FileSize > maxDownloadSize)
                {
                    Console.WriteLine($"[DOWNLOAD_IMAGE] 실패: 파일 크기 초과. Size={image.FileSize} bytes. DOWNLOAD_IMAGE_START/CHUNK 사용 필요");
                    return CreateResponse(PacketProtocol.CommandId.DOWNLOAD_IMAGE, 
                        PacketEncoder.EncodeResponse(false, "파일이 너무 큽니다. 청크 다운로드를 사용하세요 (DOWNLOAD_IMAGE_START)."));
                }

                // 8. 원본 이미지 읽기
                byte[] imageData = await File.ReadAllBytesAsync(image.FilePath);

                Console.WriteLine($"[DOWNLOAD_IMAGE] 성공: FileName={image.FileName}, Size={imageData.Length} bytes");

                // 9. 응답 패킷 생성
                var writer = new BinaryDataWriter();
                writer.WriteBool(true);
                writer.WriteString("이미지 다운로드 성공");
                writer.WriteString(image.FileName);
                writer.WriteBytes(imageData);

                return CreateResponse(PacketProtocol.CommandId.DOWNLOAD_IMAGE, writer.ToArray());
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[DOWNLOAD_IMAGE] 오류: {ex.Message}");
                Console.WriteLine($"[DOWNLOAD_IMAGE] StackTrace: {ex.StackTrace}");
                return CreateResponse(PacketProtocol.CommandId.DOWNLOAD_IMAGE, 
                    PacketEncoder.EncodeResponse(false, $"이미지 다운로드 중 오류 발생: {ex.Message}"));
            }
        }

        // ===== 청크 전송 핸들러 =====

        /// <summary>
        /// SEND_IMAGE_START 핸들러 - 업로드 세션 생성
        /// </summary>
        private async Task<BinaryPacket> HandleSendImageStartAsync(BinaryPacket packet, int? currentUserId)
        {
            try
            {
                var (chatRoomId, senderUserId, fileName, totalSize, totalChunks, contentType) = 
                    PacketDecoder.DecodeSendImageStart(packet.Data);

                Console.WriteLine($"[SEND_IMAGE_START] User={senderUserId}, File={fileName}, Size={totalSize} bytes, Chunks={totalChunks}");

                // 1. 파일 크기 검증 (5MB)
                const long maxFileSize = 5 * 1024 * 1024;
                if (totalSize > maxFileSize)
                {
                    return CreateResponse(PacketProtocol.CommandId.SEND_IMAGE_START, 
                        PacketEncoder.EncodeSendImageStartResponse(false, "파일 크기가 5MB를 초과합니다."));
                }

                // 2. 청크 수 검증
                if (totalChunks <= 0 || totalChunks > 20)
                {
                    return CreateResponse(PacketProtocol.CommandId.SEND_IMAGE_START, 
                        PacketEncoder.EncodeSendImageStartResponse(false, "청크 수가 유효하지 않습니다."));
                }

                // 3. 권한 검증 (채팅방 참여자인지 확인)
                using var scope = _serviceProvider.CreateScope();
                var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

                var isParticipant = await context.ChatRoomParticipants
                    .AnyAsync(p => p.ChatRoomId == chatRoomId && p.UserId == senderUserId);

                if (!isParticipant)
                {
                    return CreateResponse(PacketProtocol.CommandId.SEND_IMAGE_START, 
                        PacketEncoder.EncodeSendImageStartResponse(false, "권한이 없습니다."));
                }

                // 4. 세션 생성
                string sessionId = _uploadSessionManager.CreateSession(
                    chatRoomId, senderUserId, fileName, totalSize, totalChunks, contentType);

                Console.WriteLine($"[SEND_IMAGE_START] 세션 생성 성공: SessionId={sessionId}");

                return CreateResponse(PacketProtocol.CommandId.SEND_IMAGE_START, 
                    PacketEncoder.EncodeSendImageStartResponse(true, "세션 생성 성공", sessionId));
            }
            catch (InvalidOperationException ex)
            {
                Console.WriteLine($"[SEND_IMAGE_START] 오류: {ex.Message}");
                return CreateResponse(PacketProtocol.CommandId.SEND_IMAGE_START, 
                    PacketEncoder.EncodeSendImageStartResponse(false, ex.Message));
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[SEND_IMAGE_START] 오류: {ex.Message}");
                return CreateResponse(PacketProtocol.CommandId.SEND_IMAGE_START, 
                    PacketEncoder.EncodeSendImageStartResponse(false, "세션 생성 실패"));
            }
        }

        /// <summary>
        /// SEND_IMAGE_CHUNK 핸들러 - 청크 데이터 수신
        /// </summary>
        private async Task<BinaryPacket> HandleSendImageChunkAsync(BinaryPacket packet, int? currentUserId)
        {
            try
            {
                var (sessionId, chunkIndex, chunkData) = PacketDecoder.DecodeSendImageChunk(packet.Data);

                // 1. 세션 조회
                var session = _uploadSessionManager.GetSession(sessionId);
                if (session == null)
                {
                    return CreateResponse(PacketProtocol.CommandId.SEND_IMAGE_CHUNK, 
                        PacketEncoder.EncodeSendImageChunkResponse(false, "세션을 찾을 수 없습니다."));
                }

                // 2. ChunkIndex 검증
                if (chunkIndex < 0 || chunkIndex >= session.TotalChunks)
                {
                    return CreateResponse(PacketProtocol.CommandId.SEND_IMAGE_CHUNK, 
                        PacketEncoder.EncodeSendImageChunkResponse(false, "잘못된 청크 인덱스"));
                }

                // 3. 중복 청크 체크
                if (session.HasChunk(chunkIndex))
                {
                    Console.WriteLine($"[SEND_IMAGE_CHUNK] 중복 청크: SessionId={sessionId}, Chunk={chunkIndex}");
                }
                else
                {
                    // 4. 청크 저장
                    session.AddChunk(chunkIndex, chunkData);
                    Console.WriteLine($"[SEND_IMAGE_CHUNK] SessionId={sessionId}, Chunk={chunkIndex + 1}/{session.TotalChunks}, Size={chunkData.Length} bytes");
                }

                return CreateResponse(PacketProtocol.CommandId.SEND_IMAGE_CHUNK, 
                    PacketEncoder.EncodeSendImageChunkResponse(true, "청크 수신 완료"));
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[SEND_IMAGE_CHUNK] 오류: {ex.Message}");
                return CreateResponse(PacketProtocol.CommandId.SEND_IMAGE_CHUNK, 
                    PacketEncoder.EncodeSendImageChunkResponse(false, "청크 수신 실패"));
            }
            
            await Task.CompletedTask;
        }

        /// <summary>
        /// SEND_IMAGE_COMPLETE 핸들러 - 청크 재조립 및 저장
        /// </summary>
        private async Task<BinaryPacket> HandleSendImageCompleteAsync(BinaryPacket packet, int? currentUserId)
        {
            string? sessionId = null;
            
            try
            {
                sessionId = PacketDecoder.DecodeSendImageComplete(packet.Data);

                Console.WriteLine($"[SEND_IMAGE_COMPLETE] SessionId={sessionId}");

                // 1. 세션 조회
                var session = _uploadSessionManager.GetSession(sessionId);
                if (session == null)
                {
                    return CreateResponse(PacketProtocol.CommandId.SEND_IMAGE_COMPLETE, 
                        PacketEncoder.EncodeSendImageCompleteResponse(false, "세션을 찾을 수 없습니다."));
                }

                // 2. 완전성 검증
                if (!session.IsComplete())
                {
                    int received = session.ReceivedChunks.Count;
                    int total = session.TotalChunks;
                    return CreateResponse(PacketProtocol.CommandId.SEND_IMAGE_COMPLETE, 
                        PacketEncoder.EncodeSendImageCompleteResponse(false, $"청크가 완전하지 않습니다 ({received}/{total})"));
                }

                // 3. 청크 재조립
                byte[] completeImage = session.Reassemble();
                Console.WriteLine($"[SEND_IMAGE_COMPLETE] 재조립 완료: {completeImage.Length} bytes");

                using var scope = _serviceProvider.CreateScope();
                var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                var messageRepository = scope.ServiceProvider.GetRequiredService<IMessageRepository>();
                var userRepository = scope.ServiceProvider.GetRequiredService<IUserRepository>();

                // 4. 파일 저장
                var uploadDirectory = Path.Combine(Directory.GetCurrentDirectory(), "Uploads", "Images");
                if (!Directory.Exists(uploadDirectory))
                {
                    Directory.CreateDirectory(uploadDirectory);
                }

                var uniqueFileName = $"{Guid.NewGuid()}{Path.GetExtension(session.FileName)}";
                var filePath = Path.Combine(uploadDirectory, uniqueFileName);

                await File.WriteAllBytesAsync(filePath, completeImage);

                // 5. 썸네일 생성
                byte[] thumbnailData = await CreateThumbnailBytesAsync(completeImage, session.ContentType);

                // 6. 메시지 생성
                var message = new Message
                {
                    ChatRoomId = session.ChatRoomId,
                    SenderUserId = session.SenderUserId,
                    MessageType = "Image",
                    Content = session.FileName,
                    SentAt = DateTime.Now,
                    IsRead = false
                };

                var savedMessage = await messageRepository.AddAsync(message);

                // 7. 이미지 정보 저장
                var imageModel = new Models.Image
                {
                    MessageId = savedMessage.MessageId,
                    FileName = session.FileName,
                    FilePath = filePath,
                    FileSize = completeImage.Length,
                    ContentType = session.ContentType,
                    UploadedAt = DateTime.Now
                };

                context.Images.Add(imageModel);
                await context.SaveChangesAsync();

                // 8. 발신자 정보 조회
                var sender = await userRepository.GetByIdAsync(session.SenderUserId);

                Console.WriteLine($"[SEND_IMAGE_COMPLETE] 메시지 저장 완료: MessageId={savedMessage.MessageId}, ImageId={imageModel.ImageId}");

                // 9. 브로드캐스트
                byte[] messageDataBytes = PacketEncoder.EncodeNewMessage(
                    savedMessage.MessageId,
                    savedMessage.ChatRoomId,
                    savedMessage.SenderUserId,
                    sender?.UserName ?? "Unknown",
                    "Image",
                    session.FileName,
                    savedMessage.SentAt,
                    savedMessage.IsRead,
                    imageModel.ImageId,
                    session.FileName,
                    completeImage.Length,
                    session.ContentType,
                    thumbnailData
                );

                await BroadcastMessageAsync(session.ChatRoomId, session.SenderUserId, PacketProtocol.CommandId.NEW_MESSAGE, messageDataBytes);

                // 10. 세션 삭제
                _uploadSessionManager.RemoveSession(sessionId);

                // 11. 응답
                return CreateResponse(PacketProtocol.CommandId.SEND_IMAGE_COMPLETE, 
                    PacketEncoder.EncodeSendImageCompleteResponse(
                        true, 
                        "이미지 전송 성공", 
                        savedMessage.MessageId, 
                        sender?.UserName ?? "Unknown", 
                        savedMessage.SentAt, 
                        thumbnailData));
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[SEND_IMAGE_COMPLETE] 오류: {ex.Message}");
                Console.WriteLine($"[SEND_IMAGE_COMPLETE] StackTrace: {ex.StackTrace}");
                
                // 오류 발생 시 세션 삭제
                if (!string.IsNullOrEmpty(sessionId))
                {
                    _uploadSessionManager.RemoveSession(sessionId);
                }
                
                return CreateResponse(PacketProtocol.CommandId.SEND_IMAGE_COMPLETE, 
                    PacketEncoder.EncodeSendImageCompleteResponse(false, $"이미지 저장 실패: {ex.Message}"));
            }
        }

        /// <summary>
        /// SEND_IMAGE_CANCEL 핸들러 - 전송 취소
        /// </summary>
        private async Task<BinaryPacket> HandleSendImageCancelAsync(BinaryPacket packet, int? currentUserId)
        {
            try
            {
                string sessionId = PacketDecoder.DecodeSendImageCancel(packet.Data);

                var session = _uploadSessionManager.GetSession(sessionId);
                if (session != null)
                {
                    _uploadSessionManager.RemoveSession(sessionId);
                    Console.WriteLine($"[SEND_IMAGE_CANCEL] 세션 취소: SessionId={sessionId}");
                }

                return CreateResponse(PacketProtocol.CommandId.SEND_IMAGE_CANCEL, 
                    PacketEncoder.EncodeSendImageCancelResponse(true, "전송 취소 완료"));
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[SEND_IMAGE_CANCEL] 오류: {ex.Message}");
                return CreateResponse(PacketProtocol.CommandId.SEND_IMAGE_CANCEL, 
                    PacketEncoder.EncodeSendImageCancelResponse(false, "전송 취소 실패"));
            }
            
            await Task.CompletedTask;
        }

        // ===== 청크 다운로드 핸들러 =====

        /// <summary>
        /// DOWNLOAD_IMAGE_START 핸들러 - 다운로드 메타데이터 반환
        /// </summary>
        private async Task<BinaryPacket> HandleDownloadImageStartAsync(BinaryPacket packet, int? currentUserId)
        {
            using var scope = _serviceProvider.CreateScope();
            var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

            int messageId = PacketDecoder.DecodeDownloadImageStart(packet.Data);

            try
            {
                Console.WriteLine($"[DOWNLOAD_IMAGE_START] MessageId={messageId}, UserId={currentUserId}");

                // 1. 메시지 조회
                var message = await context.Messages
                    .Include(m => m.ChatRoom)
                    .FirstOrDefaultAsync(m => m.MessageId == messageId);

                if (message == null)
                {
                    return CreateResponse(PacketProtocol.CommandId.DOWNLOAD_IMAGE_START, 
                        PacketEncoder.EncodeDownloadImageStartResponse(false, "메시지를 찾을 수 없습니다."));
                }

                // 2. 이미지 메시지인지 확인
                if (message.MessageType != "Image")
                {
                    return CreateResponse(PacketProtocol.CommandId.DOWNLOAD_IMAGE_START, 
                        PacketEncoder.EncodeDownloadImageStartResponse(false, "이미지 메시지가 아닙니다."));
                }

                // 3. 권한 검증
                if (currentUserId.HasValue)
                {
                    var isParticipant = await context.ChatRoomParticipants
                        .AnyAsync(p => p.ChatRoomId == message.ChatRoomId && p.UserId == currentUserId.Value);

                    if (!isParticipant)
                    {
                        return CreateResponse(PacketProtocol.CommandId.DOWNLOAD_IMAGE_START, 
                            PacketEncoder.EncodeDownloadImageStartResponse(false, "권한이 없습니다."));
                    }
                }

                // 4. 이미지 정보 조회
                var image = await context.Images
                    .FirstOrDefaultAsync(i => i.MessageId == messageId);

                if (image == null)
                {
                    return CreateResponse(PacketProtocol.CommandId.DOWNLOAD_IMAGE_START, 
                        PacketEncoder.EncodeDownloadImageStartResponse(false, "이미지 정보를 찾을 수 없습니다."));
                }

                // 5. 파일 존재 여부 확인
                if (!File.Exists(image.FilePath))
                {
                    return CreateResponse(PacketProtocol.CommandId.DOWNLOAD_IMAGE_START, 
                        PacketEncoder.EncodeDownloadImageStartResponse(false, "이미지 파일이 존재하지 않습니다."));
                }

                // 6. 경로 조작 방지
                var uploadDirectory = Path.Combine(Directory.GetCurrentDirectory(), "Uploads", "Images");
                var fullFilePath = Path.GetFullPath(image.FilePath);
                var fullUploadPath = Path.GetFullPath(uploadDirectory);

                if (!fullFilePath.StartsWith(fullUploadPath, StringComparison.OrdinalIgnoreCase))
                {
                    return CreateResponse(PacketProtocol.CommandId.DOWNLOAD_IMAGE_START, 
                        PacketEncoder.EncodeDownloadImageStartResponse(false, "잘못된 파일 경로입니다."));
                }

                // 7. 파일 크기 제한 확인 (10MB)
                const int maxDownloadSize = 10 * 1024 * 1024;
                if (image.FileSize > maxDownloadSize)
                {
                    return CreateResponse(PacketProtocol.CommandId.DOWNLOAD_IMAGE_START, 
                        PacketEncoder.EncodeDownloadImageStartResponse(false, "파일 크기가 너무 큽니다 (최대 10MB)."));
                }

                // 8. 청크 수 계산 (400KB per chunk)
                const int chunkSize = 400 * 1024;
                int totalChunks = (int)Math.Ceiling((double)image.FileSize / chunkSize);

                Console.WriteLine($"[DOWNLOAD_IMAGE_START] 성공: FileName={image.FileName}, Size={image.FileSize} bytes, Chunks={totalChunks}");

                // 9. 메타데이터 반환
                return CreateResponse(PacketProtocol.CommandId.DOWNLOAD_IMAGE_START, 
                    PacketEncoder.EncodeDownloadImageStartResponse(
                        true, 
                        "다운로드 시작", 
                        image.FileName, 
                        image.FileSize, 
                        totalChunks));
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[DOWNLOAD_IMAGE_START] 오류: {ex.Message}");
                return CreateResponse(PacketProtocol.CommandId.DOWNLOAD_IMAGE_START, 
                    PacketEncoder.EncodeDownloadImageStartResponse(false, $"다운로드 시작 실패: {ex.Message}"));
            }
        }

        /// <summary>
        /// DOWNLOAD_IMAGE_CHUNK 핸들러 - 청크 데이터 반환
        /// </summary>
        private async Task<BinaryPacket> HandleDownloadImageChunkAsync(BinaryPacket packet, int? currentUserId)
        {
            using var scope = _serviceProvider.CreateScope();
            var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

            var (messageId, chunkIndex) = PacketDecoder.DecodeDownloadImageChunk(packet.Data);

            try
            {
                // 1. 메시지 조회
                var message = await context.Messages
                    .FirstOrDefaultAsync(m => m.MessageId == messageId);

                if (message == null || message.MessageType != "Image")
                {
                    return CreateResponse(PacketProtocol.CommandId.DOWNLOAD_IMAGE_CHUNK, 
                        PacketEncoder.EncodeDownloadImageChunkResponse(false, "메시지를 찾을 수 없습니다."));
                }

                // 2. 권한 검증
                if (currentUserId.HasValue)
                {
                    var isParticipant = await context.ChatRoomParticipants
                        .AnyAsync(p => p.ChatRoomId == message.ChatRoomId && p.UserId == currentUserId.Value);

                    if (!isParticipant)
                    {
                        return CreateResponse(PacketProtocol.CommandId.DOWNLOAD_IMAGE_CHUNK, 
                            PacketEncoder.EncodeDownloadImageChunkResponse(false, "권한이 없습니다."));
                    }
                }

                // 3. 이미지 정보 조회
                var image = await context.Images
                    .FirstOrDefaultAsync(i => i.MessageId == messageId);

                if (image == null || !File.Exists(image.FilePath))
                {
                    return CreateResponse(PacketProtocol.CommandId.DOWNLOAD_IMAGE_CHUNK, 
                        PacketEncoder.EncodeDownloadImageChunkResponse(false, "이미지 파일을 찾을 수 없습니다."));
                }

                // 4. 전체 이미지 읽기
                byte[] fullImageData = await File.ReadAllBytesAsync(image.FilePath);

                // 5. 청크 추출
                const int chunkSize = 400 * 1024;
                int totalChunks = (int)Math.Ceiling((double)fullImageData.Length / chunkSize);

                if (chunkIndex < 0 || chunkIndex >= totalChunks)
                {
                    return CreateResponse(PacketProtocol.CommandId.DOWNLOAD_IMAGE_CHUNK, 
                        PacketEncoder.EncodeDownloadImageChunkResponse(false, "잘못된 청크 인덱스"));
                }

                int offset = chunkIndex * chunkSize;
                int length = Math.Min(chunkSize, fullImageData.Length - offset);
                byte[] chunkData = new byte[length];
                Array.Copy(fullImageData, offset, chunkData, 0, length);

                Console.WriteLine($"[DOWNLOAD_IMAGE_CHUNK] MessageId={messageId}, Chunk={chunkIndex + 1}/{totalChunks}, Size={length} bytes");

                return CreateResponse(PacketProtocol.CommandId.DOWNLOAD_IMAGE_CHUNK, 
                    PacketEncoder.EncodeDownloadImageChunkResponse(true, "청크 전송 성공", chunkIndex, chunkData));
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[DOWNLOAD_IMAGE_CHUNK] 오류: {ex.Message}");
                return CreateResponse(PacketProtocol.CommandId.DOWNLOAD_IMAGE_CHUNK, 
                    PacketEncoder.EncodeDownloadImageChunkResponse(false, $"청크 전송 실패: {ex.Message}"));
            }
        }

        private async Task BroadcastChatRoomDeletedAsync(List<int> participantIds, int chatRoomId, string roomName)
        {
            byte[] data = PacketEncoder.EncodeChatRoomDeleted(chatRoomId, roomName);
            var packet = CreateResponse(PacketProtocol.CommandId.CHATROOM_DELETED, data);

            await BroadcastAsync(participantIds, packet);
            Console.WriteLine($"[CHATROOM] 채팅방 삭제 알림 브로드캐스트 완료: {participantIds.Count}명");
        }

        private async Task BroadcastMessageAsync(int chatRoomId, int senderUserId, PacketProtocol.CommandId commandId, byte[] messageData)
        {
            using var scope = _serviceProvider.CreateScope();
            var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

            var participantIds = await context.ChatRoomParticipants
                .Where(p => p.ChatRoomId == chatRoomId)
                .Select(p => p.UserId)
                .ToListAsync();

            var packet = CreateResponse(commandId, messageData);
            
            await BroadcastAsync(participantIds, packet, excludeUserId: senderUserId);
            Console.WriteLine($"[MESSAGE] 메시지 브로드캐스트 완료: ChatRoom={chatRoomId}, {participantIds.Count}명");
        }

        private async Task UpdateUserStatusAsync(int userId, string status)
        {
            using var scope = _serviceProvider.CreateScope();
            var userRepository = scope.ServiceProvider.GetRequiredService<IUserRepository>();
            await userRepository.UpdateUserStatusAsync(userId, status);
        }

        private BinaryPacket CreateResponse(PacketProtocol.CommandId commandId, byte[] data)
        {
            return new BinaryPacket
            {
                CommandId = commandId,
                Data = data
            };
        }

        private BinaryPacket CreateErrorResponse(string message)
        {
            return new BinaryPacket
            {
                CommandId = PacketProtocol.CommandId.ERROR,
                Data = PacketEncoder.EncodeResponse(false, message)
            };
        }

        private string HashPassword(string password)
        {
            using var sha256 = SHA256.Create();
            var bytes = Encoding.UTF8.GetBytes(password);
            var hash = sha256.ComputeHash(bytes);
            return Convert.ToBase64String(hash);
        }

        private async Task<byte[]> CreateThumbnailBytesAsync(byte[] imageBytes, string contentType)
        {
            const int thumbnailWidth = 200;
            const int thumbnailHeight = 200;
            const int maxThumbnailSize = 200 * 1024;
            
            try
            {
                if (imageBytes.Length <= maxThumbnailSize)
                {
                    return imageBytes;
                }

                using var inputStream = new MemoryStream(imageBytes);
                using var image = await SixLabors.ImageSharp.Image.LoadAsync(inputStream);
                
                var ratioX = (double)thumbnailWidth / image.Width;
                var ratioY = (double)thumbnailHeight / image.Height;
                var ratio = Math.Min(ratioX, ratioY);
                
                var newWidth = (int)(image.Width * ratio);
                var newHeight = (int)(image.Height * ratio);
                
                image.Mutate(x => x.Resize(new ResizeOptions
                {
                    Size = new SixLabors.ImageSharp.Size(newWidth, newHeight),
                    Mode = ResizeMode.Max,
                    Sampler = KnownResamplers.Lanczos3
                }));
                
                using var outputStream = new MemoryStream();
                await image.SaveAsJpegAsync(outputStream, new JpegEncoder { Quality = 75 });
                
                return outputStream.ToArray();
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[ERROR] 썸네일 생성 실패: {ex.Message}");
                return imageBytes.Length <= maxThumbnailSize ? imageBytes : Array.Empty<byte>();
            }
        }

        public void Stop()
        {
            _isRunning = false;
            _listener?.Stop();
            
            foreach (var session in _sessions.Values)
            {
                session.Dispose();
            }
            _sessions.Clear();
            
            _uploadSessionManager?.Dispose();
        }
    }
}
