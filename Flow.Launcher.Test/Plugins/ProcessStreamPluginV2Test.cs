using System;
using System.Buffers;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Flow.Launcher.Core.Plugin;
using NUnit.Framework;
using NUnit.Framework.Legacy;

namespace Flow.Launcher.Test.Plugins
{
    [TestFixture]
    public class ProcessStreamPluginV2Test
    {
        [Test]
        public async Task GivenSourceStream_WhenReadingThroughPipeReader_ThenDataIsReadOffThreadPoolAsync()
        {
            using var source = new ChunkedStream(Encoding.UTF8.GetBytes("hello world"));
            var reader = ProcessStreamPluginV2.CreatePipeReader(source);

            try
            {
                var result = await reader.ReadAsync();
                var data = Encoding.UTF8.GetString(result.Buffer.ToArray());

                ClassicAssert.AreEqual("hello world", data);
                ClassicAssert.AreEqual(false, source.WasReadOnThreadPoolThread);
            }
            finally
            {
                await reader.CompleteAsync();
            }
        }

        private sealed class ChunkedStream : Stream
        {
            private readonly byte[] _data;
            private bool _read;

            public ChunkedStream(byte[] data)
            {
                _data = data;
            }

            public bool? WasReadOnThreadPoolThread { get; private set; }

            public override bool CanRead => true;
            public override bool CanSeek => false;
            public override bool CanWrite => false;
            public override long Length => throw new NotSupportedException();
            public override long Position
            {
                get => throw new NotSupportedException();
                set => throw new NotSupportedException();
            }

            public override int Read(byte[] buffer, int offset, int count)
            {
                WasReadOnThreadPoolThread ??= Thread.CurrentThread.IsThreadPoolThread;

                if (_read)
                {
                    return 0;
                }

                _read = true;
                var length = Math.Min(count, _data.Length);
                Array.Copy(_data, 0, buffer, offset, length);
                return length;
            }

            public override void Flush()
            {
            }

            public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
            public override void SetLength(long value) => throw new NotSupportedException();
            public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        }
    }
}
