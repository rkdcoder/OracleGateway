using System;
using System.IO;
using System.Text;

namespace OracleGateway.SqlClr.Http
{
    internal sealed class BoundedUtf8LineReader : IDisposable
    {
        private static readonly Encoding StrictUtf8 = new UTF8Encoding(false, true);
        private readonly Stream _stream;
        private readonly int _maxLineBytes;
        private readonly long _maxTotalBytes;
        private readonly byte[] _buffer = new byte[16 * 1024];
        private int _offset;
        private int _count;
        private long _totalBytes;

        internal BoundedUtf8LineReader(Stream stream, int maxLineBytes, long maxTotalBytes)
        {
            _stream = stream ?? throw new ArgumentNullException(nameof(stream));
            _maxLineBytes = maxLineBytes;
            _maxTotalBytes = maxTotalBytes;
        }

        internal string ReadLine()
        {
            using (var line = new MemoryStream())
            {
                while (true)
                {
                    int next = ReadByte();
                    if (next < 0)
                    {
                        if (line.Length == 0) return null;
                        return Decode(line);
                    }
                    if (next == '\n') return Decode(line);
                    if (line.Length >= _maxLineBytes)
                        throw new InvalidOperationException("A linha da resposta excedeu o limite local de " + _maxLineBytes + " bytes.");
                    line.WriteByte((byte)next);
                }
            }
        }

        internal string ReadToEnd()
        {
            using (var content = new MemoryStream())
            {
                int next;
                while ((next = ReadByte()) >= 0)
                {
                    if (content.Length >= _maxLineBytes)
                        throw new InvalidOperationException("A resposta JSON excedeu o limite local de " + _maxLineBytes + " bytes.");
                    content.WriteByte((byte)next);
                }
                return Decode(content);
            }
        }

        private int ReadByte()
        {
            if (_offset >= _count)
            {
                _count = _stream.Read(_buffer, 0, _buffer.Length);
                _offset = 0;
                if (_count <= 0) return -1;
            }

            _totalBytes++;
            if (_totalBytes > _maxTotalBytes)
                throw new InvalidOperationException("A resposta HTTP excedeu o limite local de " + _maxTotalBytes + " bytes.");
            return _buffer[_offset++];
        }

        private static string Decode(MemoryStream bytes)
        {
            byte[] value = bytes.ToArray();
            int length = value.Length;
            if (length > 0 && value[length - 1] == '\r') length--;
            return StrictUtf8.GetString(value, 0, length);
        }

        public void Dispose()
        {
            _stream.Dispose();
        }
    }
}
