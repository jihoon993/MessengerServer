using System.Text;

namespace MessengerServer.TcpServer
{
    /// <summary>
    /// Pure Binary Packet 프로토콜 (No JSON)
    /// 
    /// Packet 구조:
    /// ┌────────────────────────────────────────────────────────────┐
    /// │ 4 bytes  │ 4 bytes  │ 2 bytes    │ 4 bytes                 │
    /// │ Magic    │ TotalLen │ CommandId  │ DataLen                 │
    /// │ (0xABCD) │ (uint32) │ (uint16)   │ (uint32)                │
    /// ├────────────────────────────────────────────────────────────┤
    /// │                   Variable Length Data                     │
    /// │                 (Binary Encoded Fields)                    │
    /// └────────────────────────────────────────────────────────────┘
    /// 
    /// Magic: 0xABCD1234 (패킷 시작 구분자)
    /// TotalLen: 전체 패킷 길이 (헤더 포함, Little-Endian)
    /// CommandId: 명령 ID (0-65535)
    /// DataLen: 실제 데이터 길이 (Little-Endian)
    /// 
    /// 최대 패킷 크기: 500KB (512,000 bytes)
    /// </summary>
    public static class PacketProtocol
    {
        public const uint MAGIC_NUMBER = 0xABCD1234;
        public const int HEADER_SIZE = 14; // 4+4+2+4 = 14 bytes
        public const int MAX_PACKET_SIZE = 512_000; // 500KB
        public const int MAX_DATA_SIZE = MAX_PACKET_SIZE - HEADER_SIZE;

        /// <summary>
        /// 명령 ID 정의
        /// </summary>
        public enum CommandId : ushort
        {
            // 인증 관련 (1-99)
            LOGIN = 1,
            LOGOUT = 2,
            REGISTER = 3,
            CHANGE_PASSWORD = 4,
            CHECK_USERNAME = 5,

            // 사용자 관련 (100-199)
            SEARCH_USERS = 100,

            // 채팅방 관련 (200-299)
            GET_CHATROOMS = 200,
            CREATE_CHATROOM = 201,
            DELETE_CHATROOM = 202,
            LEAVE_CHATROOM = 203,
            INVITE_USERS = 204,

            // 메시지 관련 (300-399)
            GET_MESSAGES = 300,
            SEND_MESSAGE = 301,
            SEND_IMAGE = 302,
            DOWNLOAD_IMAGE = 303,
            GET_IMAGE = 304,

            // 청크 전송 관련 (310-319)
            SEND_IMAGE_START = 310,
            SEND_IMAGE_CHUNK = 311,
            SEND_IMAGE_COMPLETE = 312,
            SEND_IMAGE_CANCEL = 313,

            // 청크 다운로드 관련 (314-317)
            DOWNLOAD_IMAGE_START = 314,
            DOWNLOAD_IMAGE_CHUNK = 315,
            DOWNLOAD_IMAGE_COMPLETE = 316,

            // 서버 푸시 알림 (1000-1099)
            NEW_MESSAGE = 1000,
            CHATROOM_CREATED = 1001,
            CHATROOM_DELETED = 1002,
            USER_LEFT_CHATROOM = 1003,
            USER_INVITED = 1004,

            // 시스템 (9000-9099)
            PING = 9000,
            PONG = 9001,
            ERROR = 9999
        }
    }

    /// <summary>
    /// Pure Binary Packet 구조체
    /// </summary>
    public class BinaryPacket
    {
        public uint Magic { get; set; } = PacketProtocol.MAGIC_NUMBER;
        public uint TotalLength { get; set; }
        public PacketProtocol.CommandId CommandId { get; set; }
        public uint DataLength { get; set; }
        public byte[] Data { get; set; } = Array.Empty<byte>();

        /// <summary>
        /// Packet을 Byte 배열로 직렬화
        /// </summary>
        public byte[] Serialize()
        {
            if (Data.Length > PacketProtocol.MAX_DATA_SIZE)
            {
                throw new InvalidOperationException(
                    $"Data size ({Data.Length} bytes) exceeds maximum ({PacketProtocol.MAX_DATA_SIZE} bytes)");
            }

            DataLength = (uint)Data.Length;
            TotalLength = (uint)(PacketProtocol.HEADER_SIZE + Data.Length);

            if (TotalLength > PacketProtocol.MAX_PACKET_SIZE)
            {
                throw new InvalidOperationException(
                    $"Packet size ({TotalLength} bytes) exceeds maximum ({PacketProtocol.MAX_PACKET_SIZE} bytes)");
            }

            byte[] packet = new byte[TotalLength];
            int offset = 0;

            // Magic (4 bytes)
            BitConverter.GetBytes(Magic).CopyTo(packet, offset);
            offset += 4;

            // TotalLength (4 bytes)
            BitConverter.GetBytes(TotalLength).CopyTo(packet, offset);
            offset += 4;

            // CommandId (2 bytes)
            BitConverter.GetBytes((ushort)CommandId).CopyTo(packet, offset);
            offset += 2;

            // DataLength (4 bytes)
            BitConverter.GetBytes(DataLength).CopyTo(packet, offset);
            offset += 4;

            // Data (Variable Length)
            if (Data.Length > 0)
            {
                Data.CopyTo(packet, offset);
            }

            return packet;
        }

        /// <summary>
        /// Byte 배열에서 Packet 역직렬화
        /// </summary>
        public static BinaryPacket Deserialize(byte[] data)
        {
            if (data.Length < PacketProtocol.HEADER_SIZE)
            {
                throw new ArgumentException($"Invalid packet size: {data.Length} bytes (minimum: {PacketProtocol.HEADER_SIZE})");
            }

            int offset = 0;

            // Magic (4 bytes)
            uint magic = BitConverter.ToUInt32(data, offset);
            offset += 4;

            if (magic != PacketProtocol.MAGIC_NUMBER)
            {
                throw new ArgumentException($"Invalid magic number: 0x{magic:X8} (expected: 0x{PacketProtocol.MAGIC_NUMBER:X8})");
            }

            // TotalLength (4 bytes)
            uint totalLength = BitConverter.ToUInt32(data, offset);
            offset += 4;

            if (totalLength != data.Length)
            {
                throw new ArgumentException($"TotalLength mismatch: expected {totalLength}, actual {data.Length}");
            }

            if (totalLength > PacketProtocol.MAX_PACKET_SIZE)
            {
                throw new ArgumentException($"Packet size ({totalLength} bytes) exceeds maximum ({PacketProtocol.MAX_PACKET_SIZE} bytes)");
            }

            // CommandId (2 bytes)
            ushort commandIdValue = BitConverter.ToUInt16(data, offset);
            offset += 2;

            // DataLength (4 bytes)
            uint dataLength = BitConverter.ToUInt32(data, offset);
            offset += 4;

            // Data (Variable Length)
            byte[] payloadData = new byte[dataLength];
            if (dataLength > 0)
            {
                Array.Copy(data, offset, payloadData, 0, (int)dataLength);
            }

            return new BinaryPacket
            {
                Magic = magic,
                TotalLength = totalLength,
                CommandId = (PacketProtocol.CommandId)commandIdValue,
                DataLength = dataLength,
                Data = payloadData
            };
        }

        /// <summary>
        /// NetworkStream에서 완전한 Packet을 읽어옴 (블로킹)
        /// </summary>
        public static async Task<BinaryPacket?> ReadFromStreamAsync(System.Net.Sockets.NetworkStream stream)
        {
            // 1. 헤더 읽기 (14 bytes)
            byte[] headerBuffer = new byte[PacketProtocol.HEADER_SIZE];
            int headerBytesRead = await ReadExactAsync(stream, headerBuffer, 0, PacketProtocol.HEADER_SIZE);

            if (headerBytesRead == 0)
            {
                return null; // 정상 종료
            }

            if (headerBytesRead < PacketProtocol.HEADER_SIZE)
            {
                throw new InvalidOperationException($"Incomplete header: {headerBytesRead}/{PacketProtocol.HEADER_SIZE} bytes");
            }

            // Magic Number 확인
            uint magic = BitConverter.ToUInt32(headerBuffer, 0);
            if (magic != PacketProtocol.MAGIC_NUMBER)
            {
                throw new InvalidOperationException($"Invalid magic number: 0x{magic:X8}");
            }

            // TotalLength 읽기
            uint totalLength = BitConverter.ToUInt32(headerBuffer, 4);

            if (totalLength < PacketProtocol.HEADER_SIZE || totalLength > PacketProtocol.MAX_PACKET_SIZE)
            {
                throw new InvalidOperationException($"Invalid packet size: {totalLength} bytes");
            }

            // 2. 전체 패킷 버퍼 할당
            byte[] packetBuffer = new byte[totalLength];
            Array.Copy(headerBuffer, packetBuffer, PacketProtocol.HEADER_SIZE);

            // 3. 나머지 데이터 읽기
            int dataSize = (int)totalLength - PacketProtocol.HEADER_SIZE;
            if (dataSize > 0)
            {
                int dataBytesRead = await ReadExactAsync(stream, packetBuffer, PacketProtocol.HEADER_SIZE, dataSize);

                if (dataBytesRead < dataSize)
                {
                    throw new InvalidOperationException($"Incomplete data: {dataBytesRead}/{dataSize} bytes");
                }
            }

            // 4. 역직렬화
            return Deserialize(packetBuffer);
        }

        /// <summary>
        /// 정확한 바이트 수만큼 읽기 (블로킹)
        /// </summary>
        private static async Task<int> ReadExactAsync(System.Net.Sockets.NetworkStream stream, byte[] buffer, int offset, int count)
        {
            int totalBytesRead = 0;
            while (totalBytesRead < count)
            {
                int bytesRead = await stream.ReadAsync(buffer, offset + totalBytesRead, count - totalBytesRead);
                if (bytesRead == 0)
                {
                    return totalBytesRead; // 연결 종료
                }
                totalBytesRead += bytesRead;
            }
            return totalBytesRead;
        }

        /// <summary>
        /// NetworkStream으로 Packet 전송
        /// </summary>
        public async Task WriteToStreamAsync(System.Net.Sockets.NetworkStream stream)
        {
            byte[] data = Serialize();
            await stream.WriteAsync(data, 0, data.Length);
            await stream.FlushAsync();
        }
    }

    /// <summary>
    /// Binary 데이터 Reader/Writer 유틸리티
    /// </summary>
    public class BinaryDataWriter
    {
        private readonly MemoryStream _stream;
        private readonly BinaryWriter _writer;

        public BinaryDataWriter()
        {
            _stream = new MemoryStream();
            _writer = new BinaryWriter(_stream, Encoding.UTF8);
        }

        public void WriteInt32(int value) => _writer.Write(value);
        public void WriteUInt32(uint value) => _writer.Write(value);
        public void WriteInt64(long value) => _writer.Write(value);
        public void WriteUInt64(ulong value) => _writer.Write(value);
        public void WriteInt16(short value) => _writer.Write(value);
        public void WriteUInt16(ushort value) => _writer.Write(value);
        public void WriteByte(byte value) => _writer.Write(value);
        public void WriteBool(bool value) => _writer.Write(value);
        public void WriteString(string value)
        {
            if (string.IsNullOrEmpty(value))
            {
                _writer.Write((ushort)0);
            }
            else
            {
                byte[] bytes = Encoding.UTF8.GetBytes(value);
                _writer.Write((ushort)bytes.Length);
                _writer.Write(bytes);
            }
        }
        public void WriteBytes(byte[] value)
        {
            _writer.Write(value.Length);
            _writer.Write(value);
        }
        public void WriteDateTime(DateTime value)
        {
            _writer.Write(value.ToBinary());
        }

        public byte[] ToArray() => _stream.ToArray();
    }

    public class BinaryDataReader
    {
        private readonly MemoryStream _stream;
        private readonly BinaryReader _reader;

        public BinaryDataReader(byte[] data)
        {
            _stream = new MemoryStream(data);
            _reader = new BinaryReader(_stream, Encoding.UTF8);
        }

        public int ReadInt32() => _reader.ReadInt32();
        public uint ReadUInt32() => _reader.ReadUInt32();
        public long ReadInt64() => _reader.ReadInt64();
        public ulong ReadUInt64() => _reader.ReadUInt64();
        public short ReadInt16() => _reader.ReadInt16();
        public ushort ReadUInt16() => _reader.ReadUInt16();
        public byte ReadByte() => _reader.ReadByte();
        public bool ReadBool() => _reader.ReadBoolean();
        public string ReadString()
        {
            ushort length = _reader.ReadUInt16();
            if (length == 0) return "";
            byte[] bytes = _reader.ReadBytes(length);
            return Encoding.UTF8.GetString(bytes);
        }
        public byte[] ReadBytes()
        {
            int length = _reader.ReadInt32();
            return _reader.ReadBytes(length);
        }
        public DateTime ReadDateTime()
        {
            long binary = _reader.ReadInt64();
            return DateTime.FromBinary(binary);
        }

        public bool CanRead => _stream.Position < _stream.Length;
    }
}
