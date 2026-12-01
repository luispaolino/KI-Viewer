using System.IO;
using System.Text;

namespace KIViewer
{
    internal static class WaveAudio
    {
        public static double Duration(string path) {
            using (var stream = File.OpenRead(path))
            using (var reader = new BinaryReader(stream)) {
                if (Tag(reader) != "RIFF") throw new IOException("Invalid WAV header.");
                long end = 8L + reader.ReadUInt32();
                if (Tag(reader) != "WAVE" || end > stream.Length) throw new IOException("Invalid WAV header.");

                uint bytesPerSecond = 0, dataSize = 0;
                while (stream.Position + 8 <= end) {
                    string tag = Tag(reader);
                    uint size = reader.ReadUInt32();
                    long chunkEnd = stream.Position + size;
                    if (chunkEnd > end) break;
                    if (tag == "fmt " && size >= 16) {
                        stream.Position += 8;
                        bytesPerSecond = reader.ReadUInt32();
                    } else if (tag == "data") {
                        dataSize = size;
                    }
                    if (bytesPerSecond != 0 && dataSize != 0)
                        return (double)dataSize / bytesPerSecond;
                    stream.Position = chunkEnd + (size & 1);
                }
                throw new IOException("The WAV is missing audio data or a valid format.");
            }
        }

        static string Tag(BinaryReader reader) {
            return Encoding.ASCII.GetString(reader.ReadBytes(4));
        }
    }
}
