using System.Collections.Concurrent;

namespace MessengerServer.TcpServer
{
    /// <summary>
    /// 이미지 업로드 세션 관리자
    /// </summary>
    public class ImageUploadSessionManager : IDisposable
    {
        private readonly ConcurrentDictionary<string, ImageUploadSession> _sessions;
        private readonly Timer _cleanupTimer;
        private readonly TimeSpan _sessionTimeout;
        private readonly TimeSpan _cleanupInterval;
        private const int MAX_SESSIONS_PER_USER = 3;
        private const int MAX_TOTAL_SESSIONS = 1000;

        public ImageUploadSessionManager(
            TimeSpan? sessionTimeout = null,
            TimeSpan? cleanupInterval = null)
        {
            _sessions = new ConcurrentDictionary<string, ImageUploadSession>();
            _sessionTimeout = sessionTimeout ?? TimeSpan.FromMinutes(5);
            _cleanupInterval = cleanupInterval ?? TimeSpan.FromSeconds(30);

            // 타임아웃된 세션 자동 정리 타이머
            _cleanupTimer = new Timer(
                CleanupExpiredSessions,
                null,
                _cleanupInterval,
                _cleanupInterval);
        }

        /// <summary>
        /// 세션 생성
        /// </summary>
        public string CreateSession(
            int chatRoomId,
            int senderUserId,
            string fileName,
            long totalSize,
            int totalChunks,
            string contentType)
        {
            // 전체 세션 수 제한
            if (_sessions.Count >= MAX_TOTAL_SESSIONS)
            {
                throw new InvalidOperationException("서버가 너무 바쁩니다. 잠시 후 다시 시도해주세요.");
            }

            // 사용자당 동시 업로드 제한
            int userSessions = _sessions.Values.Count(s => s.SenderUserId == senderUserId);
            if (userSessions >= MAX_SESSIONS_PER_USER)
            {
                throw new InvalidOperationException($"동시에 {MAX_SESSIONS_PER_USER}개 이상의 이미지를 업로드할 수 없습니다.");
            }

            string sessionId = Guid.NewGuid().ToString();
            var session = new ImageUploadSession(
                sessionId,
                chatRoomId,
                senderUserId,
                fileName,
                totalSize,
                totalChunks,
                contentType);

            if (!_sessions.TryAdd(sessionId, session))
            {
                throw new InvalidOperationException("세션 생성에 실패했습니다.");
            }

            Console.WriteLine($"[SESSION] 생성: SessionId={sessionId}, User={senderUserId}, File={fileName}, Size={totalSize} bytes, Chunks={totalChunks}");
            return sessionId;
        }

        /// <summary>
        /// 세션 조회
        /// </summary>
        public ImageUploadSession? GetSession(string sessionId)
        {
            if (_sessions.TryGetValue(sessionId, out var session))
            {
                // 만료된 세션은 null 반환
                if (session.IsExpired(_sessionTimeout))
                {
                    RemoveSession(sessionId);
                    return null;
                }
                return session;
            }
            return null;
        }

        /// <summary>
        /// 세션 삭제
        /// </summary>
        public bool RemoveSession(string sessionId)
        {
            if (_sessions.TryRemove(sessionId, out var session))
            {
                Console.WriteLine($"[SESSION] 삭제: SessionId={sessionId}, Received={session.ReceivedChunks.Count}/{session.TotalChunks}");
                return true;
            }
            return false;
        }

        /// <summary>
        /// 만료된 세션 정리
        /// </summary>
        private void CleanupExpiredSessions(object? state)
        {
            try
            {
                int removedCount = 0;
                foreach (var kvp in _sessions)
                {
                    if (kvp.Value.IsExpired(_sessionTimeout))
                    {
                        if (_sessions.TryRemove(kvp.Key, out _))
                        {
                            removedCount++;
                            Console.WriteLine($"[SESSION] 타임아웃: SessionId={kvp.Key}, Age={(DateTime.Now - kvp.Value.CreatedAt).TotalMinutes:F1}분");
                        }
                    }
                }

                if (removedCount > 0)
                {
                    Console.WriteLine($"[SESSION] 정리 완료: {removedCount}개 세션 제거, 활성 세션: {_sessions.Count}개");
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[SESSION] 정리 오류: {ex.Message}");
            }
        }

        /// <summary>
        /// 활성 세션 수
        /// </summary>
        public int ActiveSessionCount => _sessions.Count;

        /// <summary>
        /// 사용자별 세션 수
        /// </summary>
        public int GetUserSessionCount(int userId)
        {
            return _sessions.Values.Count(s => s.SenderUserId == userId);
        }

        /// <summary>
        /// 메모리 사용량 추정 (MB)
        /// </summary>
        public double EstimatedMemoryUsageMB
        {
            get
            {
                long totalBytes = _sessions.Values.Sum(s =>
                    s.ReceivedChunks.Values.Sum(chunk => chunk.Length));
                return totalBytes / (1024.0 * 1024.0);
            }
        }

        public void Dispose()
        {
            _cleanupTimer?.Dispose();
            _sessions.Clear();
        }
    }
}
