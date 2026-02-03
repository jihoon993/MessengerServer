using System.Text;

namespace MessengerServer.TcpServer
{
    /// <summary>
    /// Binary Packet Encoder - 각 명령별 데이터를 Binary로 인코딩
    /// </summary>
    public static class PacketEncoder
    {
        /// <summary>
        /// LOGIN 요청 인코딩
        /// </summary>
        public static byte[] EncodeLogin(string userName, string password)
        {
            var writer = new BinaryDataWriter();
            writer.WriteString(userName);
            writer.WriteString(password);
            return writer.ToArray();
        }

        /// <summary>
        /// LOGIN 응답 인코딩
        /// </summary>
        public static byte[] EncodeLoginResponse(bool success, string message, int userId, string userName, string? userEmail)
        {
            var writer = new BinaryDataWriter();
            writer.WriteBool(success);
            writer.WriteString(message);
            if (success)
            {
                writer.WriteInt32(userId);
                writer.WriteString(userName);
                writer.WriteString(userEmail ?? "");
                writer.WriteString("Online"); // Status 추가
            }
            return writer.ToArray();
        }

        /// <summary>
        /// REGISTER 요청 인코딩
        /// </summary>
        public static byte[] EncodeRegister(string userName, string password, string? email)
        {
            var writer = new BinaryDataWriter();
            writer.WriteString(userName);
            writer.WriteString(password);
            writer.WriteString(email ?? "");
            return writer.ToArray();
        }

        /// <summary>
        /// REGISTER 응답 인코딩 (LOGIN 응답과 동일한 구조)
        /// </summary>
        public static byte[] EncodeRegisterResponse(bool success, string message, int userId, string userName, string? userEmail)
        {
            var writer = new BinaryDataWriter();
            writer.WriteBool(success);
            writer.WriteString(message);
            if (success)
            {
                writer.WriteInt32(userId);
                writer.WriteString(userName);
                writer.WriteString(userEmail ?? "");
                writer.WriteString("Online"); // Status 추가
            }
            return writer.ToArray();
        }

        /// <summary>
        /// 기본 응답 인코딩 (Success + Message)
        /// </summary>
        public static byte[] EncodeResponse(bool success, string message)
        {
            var writer = new BinaryDataWriter();
            writer.WriteBool(success);
            writer.WriteString(message);
            return writer.ToArray();
        }

        /// <summary>
        /// GET_CHATROOMS 요청 인코딩
        /// </summary>
        public static byte[] EncodeGetChatRooms(int userId)
        {
            var writer = new BinaryDataWriter();
            writer.WriteInt32(userId);
            return writer.ToArray();
        }

        /// <summary>
        /// SEND_MESSAGE 요청 인코딩
        /// </summary>
        public static byte[] EncodeSendMessage(int chatRoomId, int senderUserId, string content)
        {
            var writer = new BinaryDataWriter();
            writer.WriteInt32(chatRoomId);
            writer.WriteInt32(senderUserId);
            writer.WriteString(content);
            return writer.ToArray();
        }

        /// <summary>
        /// SEND_IMAGE 요청 인코딩
        /// </summary>
        public static byte[] EncodeSendImage(int chatRoomId, int senderUserId, string fileName, byte[] imageData, string contentType)
        {
            var writer = new BinaryDataWriter();
            writer.WriteInt32(chatRoomId);
            writer.WriteInt32(senderUserId);
            writer.WriteString(fileName);
            writer.WriteString(contentType);
            writer.WriteBytes(imageData);
            return writer.ToArray();
        }

        /// <summary>
        /// NEW_MESSAGE 알림 인코딩
        /// </summary>
        public static byte[] EncodeNewMessage(
            int messageId, 
            int chatRoomId, 
            int senderUserId, 
            string senderName, 
            string messageType,
            string content, 
            DateTime sentAt, 
            bool isRead,
            int? imageId = null,
            string? fileName = null,
            long? fileSize = null,
            string? contentType = null,
            byte[]? thumbnailData = null)
        {
            var writer = new BinaryDataWriter();
            writer.WriteInt32(messageId);
            writer.WriteInt32(chatRoomId);
            writer.WriteInt32(senderUserId);
            writer.WriteString(senderName);
            writer.WriteString(messageType);
            writer.WriteString(content);
            writer.WriteDateTime(sentAt);
            writer.WriteBool(isRead);

            // 이미지 정보 (선택적)
            writer.WriteBool(imageId.HasValue);
            if (imageId.HasValue)
            {
                writer.WriteInt32(imageId.Value);
                writer.WriteString(fileName ?? "");
                writer.WriteInt64(fileSize ?? 0);
                writer.WriteString(contentType ?? "");
                
                // 썸네일 데이터
                if (thumbnailData != null && thumbnailData.Length > 0)
                {
                    writer.WriteBytes(thumbnailData);
                }
                else
                {
                    writer.WriteInt32(0); // 빈 배열
                }
            }

            return writer.ToArray();
        }

        /// <summary>
        /// CREATE_CHATROOM 요청 인코딩
        /// </summary>
        public static byte[] EncodeCreateChatRoom(string roomName, bool isGroup, int ownerUserId, int[] participantIds)
        {
            var writer = new BinaryDataWriter();
            writer.WriteString(roomName);
            writer.WriteBool(isGroup);
            writer.WriteInt32(ownerUserId);
            writer.WriteInt32(participantIds.Length);
            foreach (var id in participantIds)
            {
                writer.WriteInt32(id);
            }
            return writer.ToArray();
        }

        /// <summary>
        /// CHECK_USERNAME 요청 인코딩
        /// </summary>
        public static byte[] EncodeCheckUsername(string userName)
        {
            var writer = new BinaryDataWriter();
            writer.WriteString(userName);
            return writer.ToArray();
        }

        /// <summary>
        /// CHECK_USERNAME 응답 인코딩
        /// </summary>
        public static byte[] EncodeCheckUsernameResponse(bool success, string message, bool available)
        {
            var writer = new BinaryDataWriter();
            writer.WriteBool(success);
            writer.WriteString(message);
            writer.WriteBool(available);
            return writer.ToArray();
        }

        /// <summary>
        /// SEARCH_USERS 요청 인코딩
        /// </summary>
        public static byte[] EncodeSearchUsers(string searchTerm)
        {
            var writer = new BinaryDataWriter();
            writer.WriteString(searchTerm);
            return writer.ToArray();
        }

        /// <summary>
        /// GET_MESSAGES 요청 인코딩
        /// </summary>
        public static byte[] EncodeGetMessages(int chatRoomId)
        {
            var writer = new BinaryDataWriter();
            writer.WriteInt32(chatRoomId);
            return writer.ToArray();
        }

        /// <summary>
        /// DELETE_CHATROOM 요청 인코딩
        /// </summary>
        public static byte[] EncodeDeleteChatRoom(int chatRoomId)
        {
            var writer = new BinaryDataWriter();
            writer.WriteInt32(chatRoomId);
            return writer.ToArray();
        }

        /// <summary>
        /// LEAVE_CHATROOM 요청 인코딩
        /// </summary>
        public static byte[] EncodeLeaveChatRoom(int chatRoomId, int userId)
        {
            var writer = new BinaryDataWriter();
            writer.WriteInt32(chatRoomId);
            writer.WriteInt32(userId);
            return writer.ToArray();
        }

        /// <summary>
        /// INVITE_USERS 요청 인코딩
        /// </summary>
        public static byte[] EncodeInviteUsers(int chatRoomId, int[] userIds)
        {
            var writer = new BinaryDataWriter();
            writer.WriteInt32(chatRoomId);
            writer.WriteInt32(userIds.Length);
            foreach (var id in userIds)
            {
                writer.WriteInt32(id);
            }
            return writer.ToArray();
        }

        /// <summary>
        /// GET_IMAGE 요청 인코딩
        /// </summary>
        public static byte[] EncodeGetImage(int imageId, bool thumbnail)
        {
            var writer = new BinaryDataWriter();
            writer.WriteInt32(imageId);
            writer.WriteBool(thumbnail);
            return writer.ToArray();
        }

        /// <summary>
        /// CHANGE_PASSWORD 요청 인코딩
        /// </summary>
        public static byte[] EncodeChangePassword(int userId, string currentPassword, string newPassword)
        {
            var writer = new BinaryDataWriter();
            writer.WriteInt32(userId);
            writer.WriteString(currentPassword);
            writer.WriteString(newPassword);
            return writer.ToArray();
        }

        /// <summary>
        /// CHATROOM_DELETED 알림 인코딩
        /// </summary>
        public static byte[] EncodeChatRoomDeleted(int chatRoomId, string roomName)
        {
            var writer = new BinaryDataWriter();
            writer.WriteInt32(chatRoomId);
            writer.WriteString(roomName);
            return writer.ToArray();
        }

        /// <summary>
        /// CHATROOM_CREATED 알림 인코딩 (참여자들에게 브로드캐스트)
        /// </summary>
        public static byte[] EncodeChatRoomCreated(
            int chatRoomId,
            string roomName,
            bool isGroup,
            int ownerUserId,
            DateTime createdAt,
            List<(int UserId, string UserName, string Email, string Status)> participants)
        {
            var writer = new BinaryDataWriter();
            writer.WriteInt32(chatRoomId);
            writer.WriteString(roomName);
            writer.WriteBool(isGroup);
            writer.WriteInt32(ownerUserId);
            writer.WriteDateTime(createdAt);
            
            // 참여자 목록
            writer.WriteInt32(participants.Count);
            foreach (var participant in participants)
            {
                writer.WriteInt32(participant.UserId);
                writer.WriteString(participant.UserName);
                writer.WriteString(participant.Email);
                writer.WriteString(participant.Status);
            }
            
            return writer.ToArray();
        }

        /// <summary>
        /// USER_LEFT_CHATROOM 알림 인코딩
        /// </summary>
        public static byte[] EncodeUserLeftChatRoom(int chatRoomId, int userId, int? newOwnerId)
        {
            var writer = new BinaryDataWriter();
            writer.WriteInt32(chatRoomId);
            writer.WriteInt32(userId);
            writer.WriteBool(newOwnerId.HasValue);
            if (newOwnerId.HasValue)
            {
                writer.WriteInt32(newOwnerId.Value);
            }
            return writer.ToArray();
        }

        /// <summary>
        /// GET_CHATROOMS 응답 인코딩 (참여자 전체 정보 + LastMessage 포함)
        /// </summary>
        public static byte[] EncodeGetChatRoomsResponse(
            bool success, 
            string message, 
            List<(
                int ChatRoomId, 
                string RoomName, 
                bool IsGroup, 
                int OwnerUserId, 
                DateTime CreatedAt, 
                List<(int UserId, string UserName, string Email, string Status)> Participants,
                (int MessageId, string Content, DateTime SentAt, string SenderName)? LastMessage
            )> chatRooms)
        {
            var writer = new BinaryDataWriter();
            writer.WriteBool(success);
            writer.WriteString(message);
            writer.WriteInt32(chatRooms.Count);

            foreach (var room in chatRooms)
            {
                writer.WriteInt32(room.ChatRoomId);
                writer.WriteString(room.RoomName);
                writer.WriteBool(room.IsGroup);
                writer.WriteInt32(room.OwnerUserId);
                writer.WriteDateTime(room.CreatedAt);
                
                // 참여자 전체 정보
                writer.WriteInt32(room.Participants.Count);
                foreach (var participant in room.Participants)
                {
                    writer.WriteInt32(participant.UserId);
                    writer.WriteString(participant.UserName);
                    writer.WriteString(participant.Email);
                    writer.WriteString(participant.Status);
                }

                // LastMessage (선택적)
                writer.WriteBool(room.LastMessage.HasValue);
                if (room.LastMessage.HasValue)
                {
                    writer.WriteInt32(room.LastMessage.Value.MessageId);
                    writer.WriteString(room.LastMessage.Value.Content);
                    writer.WriteDateTime(room.LastMessage.Value.SentAt);
                    writer.WriteString(room.LastMessage.Value.SenderName);
                }
            }

            return writer.ToArray();
        }

        /// <summary>
        /// GET_MESSAGES 응답 인코딩 (이미지 전체 정보 포함)
        /// </summary>
        public static byte[] EncodeGetMessagesResponse(
            bool success, 
            string message, 
            List<(
                int MessageId, 
                int ChatRoomId, 
                int SenderUserId, 
                string SenderName, 
                string MessageType, 
                string Content, 
                DateTime SentAt, 
                bool IsRead, 
                (int ImageId, string FileName, long FileSize, string ContentType, byte[] ThumbnailData)? ImageInfo
            )> messages)
        {
            var writer = new BinaryDataWriter();
            writer.WriteBool(success);
            writer.WriteString(message);
            writer.WriteInt32(messages.Count);

            foreach (var msg in messages)
            {
                writer.WriteInt32(msg.MessageId);
                writer.WriteInt32(msg.ChatRoomId);
                writer.WriteInt32(msg.SenderUserId);
                writer.WriteString(msg.SenderName);
                writer.WriteString(msg.MessageType);
                writer.WriteString(msg.Content);
                writer.WriteDateTime(msg.SentAt);
                writer.WriteBool(msg.IsRead);
                
                // 이미지 전체 정보 (선택적)
                writer.WriteBool(msg.ImageInfo.HasValue);
                if (msg.ImageInfo.HasValue)
                {
                    writer.WriteInt32(msg.ImageInfo.Value.ImageId);
                    writer.WriteString(msg.ImageInfo.Value.FileName);
                    writer.WriteInt64(msg.ImageInfo.Value.FileSize);
                    writer.WriteString(msg.ImageInfo.Value.ContentType);
                    writer.WriteBytes(msg.ImageInfo.Value.ThumbnailData);
                }
            }

            return writer.ToArray();
        }

        /// <summary>
        /// SEND_MESSAGE 응답 인코딩
        /// </summary>
        public static byte[] EncodeSendMessageResponse(bool success, string message, int messageId, string senderName, DateTime sentAt)
        {
            var writer = new BinaryDataWriter();
            writer.WriteBool(success);
            writer.WriteString(message);
            writer.WriteInt32(messageId);
            writer.WriteString(senderName);
            writer.WriteDateTime(sentAt);
            return writer.ToArray();
        }

        /// <summary>
        /// SEND_IMAGE 응답 인코딩
        /// </summary>
        public static byte[] EncodeSendImageResponse(bool success, string message, int messageId, string senderName, DateTime sentAt, byte[] thumbnailData)
        {
            var writer = new BinaryDataWriter();
            writer.WriteBool(success);
            writer.WriteString(message);
            writer.WriteInt32(messageId);
            writer.WriteString(senderName);
            writer.WriteDateTime(sentAt);
            writer.WriteBytes(thumbnailData);
            return writer.ToArray();
        }

        /// <summary>
        /// USER_INVITED 알림 인코딩
        /// </summary>
        public static byte[] EncodeUserInvited(int chatRoomId, string roomName, List<int> invitedUserIds, int invitedByUserId, string invitedByUserName)
        {
            var writer = new BinaryDataWriter();
            writer.WriteInt32(chatRoomId);
            writer.WriteString(roomName);

            writer.WriteInt32(invitedUserIds.Count);
            foreach (var userId in invitedUserIds)
            {
                writer.WriteInt32(userId);
            }

            writer.WriteInt32(invitedByUserId);
            writer.WriteString(invitedByUserName);
            return writer.ToArray();
        }

        /// <summary>
        /// SEARCH_USERS 응답 인코딩
        /// </summary>
        public static byte[] EncodeSearchUsersResponse(bool success, string message, List<(int UserId, string UserName, string Email, string Status)> users)
        {
            var writer = new BinaryDataWriter();
            writer.WriteBool(success);
            writer.WriteString(message);
            writer.WriteInt32(users.Count);

            foreach (var user in users)
            {
                writer.WriteInt32(user.UserId);
                writer.WriteString(user.UserName);
                writer.WriteString(user.Email);
                writer.WriteString(user.Status);
            }

            return writer.ToArray();
        }

        // ===== 청크 전송 관련 =====

        /// <summary>
        /// SEND_IMAGE_START 응답 인코드
        /// </summary>
        public static byte[] EncodeSendImageStartResponse(bool success, string message, string? sessionId = null)
        {
            var writer = new BinaryDataWriter();
            writer.WriteBool(success);
            writer.WriteString(message);
            if (success && !string.IsNullOrEmpty(sessionId))
            {
                writer.WriteString(sessionId);
            }
            return writer.ToArray();
        }

        /// <summary>
        /// SEND_IMAGE_CHUNK 응답 인코드
        /// </summary>
        public static byte[] EncodeSendImageChunkResponse(bool success, string message)
        {
            var writer = new BinaryDataWriter();
            writer.WriteBool(success);
            writer.WriteString(message);
            return writer.ToArray();
        }

        /// <summary>
        /// SEND_IMAGE_COMPLETE 응답 인코드
        /// </summary>
        public static byte[] EncodeSendImageCompleteResponse(
            bool success, 
            string message, 
            int messageId = 0, 
            string senderName = "", 
            DateTime? sentAt = null, 
            byte[]? thumbnailData = null)
        {
            var writer = new BinaryDataWriter();
            writer.WriteBool(success);
            writer.WriteString(message);
            
            if (success)
            {
                writer.WriteInt32(messageId);
                writer.WriteString(senderName);
                writer.WriteDateTime(sentAt ?? DateTime.Now);
                
                if (thumbnailData != null && thumbnailData.Length > 0)
                {
                    writer.WriteBytes(thumbnailData);
                }
                else
                {
                    writer.WriteInt32(0); // 빈 배열
                }
            }
            
            return writer.ToArray();
        }

        /// <summary>
        /// SEND_IMAGE_CANCEL 응답 인코드
        /// </summary>
        public static byte[] EncodeSendImageCancelResponse(bool success, string message)
        {
            var writer = new BinaryDataWriter();
            writer.WriteBool(success);
            writer.WriteString(message);
            return writer.ToArray();
        }

        // ===== 청크 다운로드 관련 =====

        /// <summary>
        /// DOWNLOAD_IMAGE_START 응답 인코드 (메타데이터 반환)
        /// </summary>
        public static byte[] EncodeDownloadImageStartResponse(
            bool success, 
            string message, 
            string? fileName = null,
            long fileSize = 0,
            int totalChunks = 0)
        {
            var writer = new BinaryDataWriter();
            writer.WriteBool(success);
            writer.WriteString(message);
            
            if (success)
            {
                writer.WriteString(fileName ?? "");
                writer.WriteInt64(fileSize);
                writer.WriteInt32(totalChunks);
            }
            
            return writer.ToArray();
        }

        /// <summary>
        /// DOWNLOAD_IMAGE_CHUNK 응답 인코드
        /// </summary>
        public static byte[] EncodeDownloadImageChunkResponse(
            bool success,
            string message,
            int chunkIndex = 0,
            byte[]? chunkData = null)
        {
            var writer = new BinaryDataWriter();
            writer.WriteBool(success);
            writer.WriteString(message);
            
            if (success && chunkData != null)
            {
                writer.WriteInt32(chunkIndex);
                writer.WriteBytes(chunkData);
            }
            
            return writer.ToArray();
        }
    }

    /// <summary>
    /// Binary Packet Decoder - Binary 데이터를 파싱
    /// </summary>
    public static class PacketDecoder
    {
        /// <summary>
        /// LOGIN 요청 디코딩
        /// </summary>
        public static (string userName, string password) DecodeLogin(byte[] data)
        {
            var reader = new BinaryDataReader(data);
            string userName = reader.ReadString();
            string password = reader.ReadString();
            return (userName, password);
        }

        /// <summary>
        /// REGISTER 요청 디코딩
        /// </summary>
        public static (string userName, string password, string email) DecodeRegister(byte[] data)
        {
            var reader = new BinaryDataReader(data);
            string userName = reader.ReadString();
            string password = reader.ReadString();
            string email = reader.ReadString();
            return (userName, password, email);
        }

        /// <summary>
        /// GET_CHATROOMS 요청 디코딩
        /// </summary>
        public static int DecodeGetChatRooms(byte[] data)
        {
            var reader = new BinaryDataReader(data);
            return reader.ReadInt32();
        }

        /// <summary>
        /// SEND_MESSAGE 요청 디코딩
        /// </summary>
        public static (int chatRoomId, int senderUserId, string content) DecodeSendMessage(byte[] data)
        {
            var reader = new BinaryDataReader(data);
            int chatRoomId = reader.ReadInt32();
            int senderUserId = reader.ReadInt32();
            string content = reader.ReadString();
            return (chatRoomId, senderUserId, content);
        }

        /// <summary>
        /// SEND_IMAGE 요청 디코딩
        /// </summary>
        public static (int chatRoomId, int senderUserId, string fileName, byte[] imageData, string contentType) DecodeSendImage(byte[] data)
        {
            var reader = new BinaryDataReader(data);
            int chatRoomId = reader.ReadInt32();
            int senderUserId = reader.ReadInt32();
            string fileName = reader.ReadString();
            string contentType = reader.ReadString();
            byte[] imageData = reader.ReadBytes();
            return (chatRoomId, senderUserId, fileName, imageData, contentType);
        }

        /// <summary>
        /// CREATE_CHATROOM 요청 디코딩
        /// </summary>
        public static (string roomName, bool isGroup, int ownerUserId, int[] participantIds) DecodeCreateChatRoom(byte[] data)
        {
            var reader = new BinaryDataReader(data);
            string roomName = reader.ReadString();
            bool isGroup = reader.ReadBool();
            int ownerUserId = reader.ReadInt32();
            int count = reader.ReadInt32();
            int[] participantIds = new int[count];
            for (int i = 0; i < count; i++)
            {
                participantIds[i] = reader.ReadInt32();
            }
            return (roomName, isGroup, ownerUserId, participantIds);
        }

        /// <summary>
        /// CHECK_USERNAME 요청 디코딩
        /// </summary>
        public static string DecodeCheckUsername(byte[] data)
        {
            var reader = new BinaryDataReader(data);
            return reader.ReadString();
        }

        /// <summary>
        /// SEARCH_USERS 요청 디코딩
        /// </summary>
        public static string DecodeSearchUsers(byte[] data)
        {
            var reader = new BinaryDataReader(data);
            return reader.ReadString();
        }

        /// <summary>
        /// GET_MESSAGES 요청 디코딩
        /// </summary>
        public static int DecodeGetMessages(byte[] data)
        {
            var reader = new BinaryDataReader(data);
            return reader.ReadInt32();
        }

        /// <summary>
        /// DELETE_CHATROOM 요청 디코딩
        /// </summary>
        public static int DecodeDeleteChatRoom(byte[] data)
        {
            var reader = new BinaryDataReader(data);
            return reader.ReadInt32();
        }

        /// <summary>
        /// LEAVE_CHATROOM 요청 디코딩
        /// </summary>
        public static (int chatRoomId, int userId) DecodeLeaveChatRoom(byte[] data)
        {
            var reader = new BinaryDataReader(data);
            int chatRoomId = reader.ReadInt32();
            int userId = reader.ReadInt32();
            return (chatRoomId, userId);
        }

        /// <summary>
        /// INVITE_USERS 요청 디코딩
        /// </summary>
        public static (int chatRoomId, int[] userIds) DecodeInviteUsers(byte[] data)
        {
            var reader = new BinaryDataReader(data);
            int chatRoomId = reader.ReadInt32();
            int count = reader.ReadInt32();
            int[] userIds = new int[count];
            for (int i = 0; i < count; i++)
            {
                userIds[i] = reader.ReadInt32();
            }
            return (chatRoomId, userIds);
        }

        /// <summary>
        /// GET_IMAGE 요청 디코딩
        /// </summary>
        public static (int imageId, bool thumbnail) DecodeGetImage(byte[] data)
        {
            var reader = new BinaryDataReader(data);
            int imageId = reader.ReadInt32();
            bool thumbnail = reader.ReadBool();
            return (imageId, thumbnail);
        }

        /// <summary>
        /// DOWNLOAD_IMAGE 요청 디코딩
        /// </summary>
        public static int DecodeDownloadImage(byte[] data)
        {
            var reader = new BinaryDataReader(data);
            return reader.ReadInt32(); // MessageId
        }

        /// <summary>
        /// CHANGE_PASSWORD 요청 디코드
        /// </summary>
        public static (int userId, string currentPassword, string newPassword) DecodeChangePassword(byte[] data)
        {
            var reader = new BinaryDataReader(data);
            int userId = reader.ReadInt32();
            string currentPassword = reader.ReadString();
            string newPassword = reader.ReadString();
            return (userId, currentPassword, newPassword);
        }

        // ===== 청크 전송 관련 =====

        /// <summary>
        /// SEND_IMAGE_START 요청 디코드
        /// </summary>
        public static (int chatRoomId, int senderUserId, string fileName, long totalSize, int totalChunks, string contentType) DecodeSendImageStart(byte[] data)
        {
            var reader = new BinaryDataReader(data);
            int chatRoomId = reader.ReadInt32();
            int senderUserId = reader.ReadInt32();
            string fileName = reader.ReadString();
            long totalSize = reader.ReadInt64();
            int totalChunks = reader.ReadInt32();
            string contentType = reader.ReadString();
            return (chatRoomId, senderUserId, fileName, totalSize, totalChunks, contentType);
        }

        /// <summary>
        /// SEND_IMAGE_CHUNK 요청 디코드
        /// </summary>
        public static (string sessionId, int chunkIndex, byte[] chunkData) DecodeSendImageChunk(byte[] data)
        {
            var reader = new BinaryDataReader(data);
            string sessionId = reader.ReadString();
            int chunkIndex = reader.ReadInt32();
            byte[] chunkData = reader.ReadBytes();
            return (sessionId, chunkIndex, chunkData);
        }

        /// <summary>
        /// SEND_IMAGE_COMPLETE 요청 디코드
        /// </summary>
        public static string DecodeSendImageComplete(byte[] data)
        {
            var reader = new BinaryDataReader(data);
            return reader.ReadString(); // SessionId
        }

        /// <summary>
        /// SEND_IMAGE_CANCEL 요청 디코드
        /// </summary>
        public static string DecodeSendImageCancel(byte[] data)
        {
            var reader = new BinaryDataReader(data);
            return reader.ReadString(); // SessionId
        }

        // ===== 청크 다운로드 관련 =====

        /// <summary>
        /// DOWNLOAD_IMAGE_START 요청 디코드
        /// </summary>
        public static int DecodeDownloadImageStart(byte[] data)
        {
            var reader = new BinaryDataReader(data);
            return reader.ReadInt32(); // MessageId
        }

        /// <summary>
        /// DOWNLOAD_IMAGE_CHUNK 요청 디코드
        /// </summary>
        public static (int messageId, int chunkIndex) DecodeDownloadImageChunk(byte[] data)
        {
            var reader = new BinaryDataReader(data);
            int messageId = reader.ReadInt32();
            int chunkIndex = reader.ReadInt32();
            return (messageId, chunkIndex);
        }
    }
}
