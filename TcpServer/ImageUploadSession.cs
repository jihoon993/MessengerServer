using System.Collections.Concurrent;

namespace MessengerServer.TcpServer
{
    /// <summary>
    /// 이미지 청크 업로드 세션
    /// </summary>
    public class ImageUploadSession
    {
        public string SessionId { get; }
        public int ChatRoomId { get; }
        public int SenderUserId { get; }
        public string FileName { get; }
        public long TotalSize { get; }
        public int TotalChunks { get; }
        public string ContentType { get; }
        public ConcurrentDictionary<int, byte[]> ReceivedChunks { get; }
        public DateTime CreatedAt { get; }
        public DateTime LastActivityAt { get; private set; }

        public ImageUploadSession(
            string sessionId,
            int chatRoomId,
            int senderUserId,
            string fileName,
            long totalSize,
            int totalChunks,
            string contentType)
        {
            SessionId = sessionId;
            ChatRoomId = chatRoomId;
            SenderUserId = senderUserId;
            FileName = fileName;
            TotalSize = totalSize;
            TotalChunks = totalChunks;
            ContentType = contentType;
            ReceivedChunks = new ConcurrentDictionary<int, byte[]>();
            CreatedAt = DateTime.Now;
            LastActivityAt = DateTime.Now;
        }

        /// <summary>
        /// 청크 추가
        /// </summary>
        public bool AddChunk(int chunkIndex, byte[] chunkData)
        {
            if (ReceivedChunks.TryAdd(chunkIndex, chunkData))
            {
                LastActivityAt = DateTime.Now;
                return true;
            }
            return false;
        }

        /// <summary>
        /// 청크 존재 여부 확인
        /// </summary>
        public bool HasChunk(int chunkIndex)
        {
            return ReceivedChunks.ContainsKey(chunkIndex);
        }

        /// <summary>
        /// 모든 청크가 수신되었는지 확인
        /// </summary>
        public bool IsComplete()
        {
            return ReceivedChunks.Count == TotalChunks;
        }

        /// <summary>
        /// 청크를 순서대로 재조립
        /// </summary>
        public byte[] Reassemble()
        {
            byte[] result = new byte[TotalSize];
            int offset = 0;

            for (int i = 0; i < TotalChunks; i++)
            {
                if (!ReceivedChunks.TryGetValue(i, out var chunk))
                {
                    throw new InvalidOperationException($"Missing chunk at index {i}");
                }

                Array.Copy(chunk, 0, result, offset, chunk.Length);
                offset += chunk.Length;
            }

            return result;
        }

        /// <summary>
        /// 마지막 활동 시간 업데이트
        /// </summary>
        public void UpdateLastActivity()
        {
            LastActivityAt = DateTime.Now;
        }

        /// <summary>
        /// 세션이 만료되었는지 확인 (기본 5분)
        /// </summary>
        public bool IsExpired(TimeSpan timeout)
        {
            return DateTime.Now - LastActivityAt > timeout;
        }
    }
}
