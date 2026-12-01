using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;

namespace KIViewer
{
    // The prepared library is a cache for these supported source revisions.
    // Selecting ROMs changes source availability without moving/rebuilding that cache.
    internal sealed class RomFolder
    {
        internal readonly string Root;
        readonly bool[] available = new bool[3];
        readonly string[] problems = new string[3];
        internal static readonly string SettingsFile = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "KI Viewer", "games-folder.txt");
        internal int Count { get { return available.Count(value => value); } }
        internal string Summary { get { return String.Join(", ", Enumerable.Range(0, 3).Where(Available).Select(i => Library.Games[i])); } }
        internal bool Available(int game) { return game >= 0 && game < available.Length && available[game]; }
        internal string Problem(int game) { return problems[game]; }

        RomFolder(string path) { Root = Path.GetFullPath(path); }

        internal static string DefaultPath(string libraryRoot) {
            string adjacent = Path.GetFullPath(Path.Combine(libraryRoot, "..", "Game"));
            if (Directory.Exists(adjacent)) return adjacent;
            string local = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Game");
            return Directory.Exists(local) ? local : adjacent;
        }

        internal static RomFolder Restore(string libraryRoot) {
            return Restore(libraryRoot, SettingsFile);
        }

        internal static RomFolder Restore(string libraryRoot, string settingsFile) {
            string path = DefaultPath(libraryRoot);
            try {
                if (File.Exists(settingsFile)) {
                    string saved = File.ReadAllText(settingsFile).Trim();
                    if (saved.Length > 0) path = Path.GetFullPath(saved);
                }
            } catch (IOException) { } catch (UnauthorizedAccessException) { } catch (ArgumentException) { } catch (NotSupportedException) { }
            return Scan(path);
        }

        internal void Save(string settingsFile) {
            string parent = Path.GetDirectoryName(Path.GetFullPath(settingsFile));
            Directory.CreateDirectory(parent);
            string temp = Path.Combine(parent, Guid.NewGuid().ToString("N") + ".tmp");
            try {
                File.WriteAllText(temp, Root);
                if (File.Exists(settingsFile)) File.Replace(temp, settingsFile, null);
                else File.Move(temp, settingsFile);
            } finally { if (File.Exists(temp)) File.Delete(temp); }
        }

        internal static RomFolder Scan(string path) {
            var result = new RomFolder(path);
            if (!Directory.Exists(result.Root)) {
                for (int i = 0; i < 3; i++) result.problems[i] = "Games folder was not found. Choose its new location in the inspector.";
                return result;
            }
            for (int i = 0; i < 3; i++) {
                try {
                    if (i == 2) result.FindGold();
                    else result.FindArcade(i);
                    result.available[i] = true;
                } catch (IOException error) { result.problems[i] = error.Message; }
                  catch (UnauthorizedAccessException error) { result.problems[i] = error.Message; }
                  catch (InvalidDataException error) { result.problems[i] = error.Message; }
            }
            return result;
        }

        void FindArcade(int game) {
            string set = Library.Sets[game], sub = Path.Combine(Root, set);
            string archive = new[] {Path.Combine(Root, set + ".zip"), Path.Combine(sub, set + ".zip")}.FirstOrDefault(File.Exists);
            string boot = game == 0 ? "ki-l15d.u98" : "ki2-l14.u98";
            string digest = game == 0 ? "607394d4ba1713f38c2cb5159303cace9cde991e" : "aa7a2a9d72a47dd0ea2ee7b2776b79288060b179";
            var sounds = (game == 0 ? new[] {"u10-l1","u11-l1","u12-l1","u13-l1","u33-l1","u34-l1","u35-l1","u36-l1"} :
                new[] {"ki2_l1.u10","ki2_l1.u11","ki2_l1.u12","ki2_l1.u13","ki2_l1.u33","ki2_l1.u34","ki2_l1.u35","ki2_l1.u36"});
            if (archive != null) {
                using (var zip = ZipFile.OpenRead(archive)) {
                    var entry = zip.Entries.FirstOrDefault(item => String.Equals(item.Name, boot, StringComparison.OrdinalIgnoreCase));
                    if (entry == null || entry.Length != 524288) throw new IOException(set + ".zip does not contain the supported " + boot + " boot ROM.");
                    using (var stream = entry.Open()) if (Hash(stream) != digest) throw new IOException("Unsupported boot ROM revision in " + set + ".zip.");
                    if (sounds.Any(name => !zip.Entries.Any(item => String.Equals(item.Name, name, StringComparison.OrdinalIgnoreCase) && item.Length == 524288)))
                        throw new IOException(set + ".zip is missing sound ROMs.");
                }
            } else {
                string folder = new[] {sub, Root}.FirstOrDefault(dir => File.Exists(Path.Combine(dir, boot)));
                if (folder == null) throw new IOException("Missing " + set + ".zip (or extracted " + boot + ").");
                using (var stream = File.OpenRead(Path.Combine(folder, boot))) if (Hash(stream) != digest) throw new IOException("Unsupported " + boot + " revision.");
                if (sounds.Any(name => !File.Exists(Path.Combine(folder, name)) || new FileInfo(Path.Combine(folder, name)).Length != 524288))
                    throw new IOException("The " + set + " folder is missing sound ROMs.");
            }
            string disk = new[] {Path.Combine(sub, set + ".chd"), Path.Combine(Root, set + ".chd")}.FirstOrDefault(File.Exists);
            if (disk == null) throw new IOException("Missing " + set + "/" + set + ".chd or " + set + ".chd.");
            var header = new byte[124];
            using (var stream = File.OpenRead(disk)) {
                if (stream.Length <= 124 || stream.Read(header, 0, header.Length) < 108 || System.Text.Encoding.ASCII.GetString(header, 0, 8) != "MComprHD")
                    throw new IOException("The " + set + ".chd file is not a valid CHD.");
            }
            string sha = game == 0 ? "81d833236e994528d1482979261401b198d1ca53" : "e7c9291b4648eae0012ea0cc230731ed4987d1d5";
            // CHD v4 and v5 keep their SHA-1 fields at different header offsets.
            // Both supported dumps' combined SHA-1 is retained in this header.
            string hex = BitConverter.ToString(header).Replace("-", "").ToLowerInvariant();
            if (!hex.Contains(sha)) throw new IOException("Unsupported disk revision in " + set + ".chd.");
        }

        void FindGold() {
            foreach (string folder in new[] {Root, Path.Combine(Root, "kigold")}.Where(Directory.Exists)) {
                foreach (string file in Directory.GetFiles(folder).OrderBy(file => Path.GetFileName(file).IndexOf("gold", StringComparison.OrdinalIgnoreCase) >= 0 ? 0 : 1)) {
                    try {
                        string extension = Path.GetExtension(file).ToLowerInvariant();
                        if (extension == ".z64" || extension == ".v64" || extension == ".n64") {
                            using (var stream = File.OpenRead(file)) if (IsGold(stream)) return;
                        } else if (extension == ".zip") {
                            using (var zip = ZipFile.OpenRead(file)) {
                                foreach (var entry in zip.Entries) {
                                    string type = Path.GetExtension(entry.Name).ToLowerInvariant();
                                    if ((type == ".z64" || type == ".v64" || type == ".n64") && entry.Length == 12582912)
                                        using (var stream = entry.Open()) if (IsGold(stream)) return;
                                }
                            }
                        }
                    } catch (IOException) { } catch (InvalidDataException) { } catch (UnauthorizedAccessException) { }
                }
            }
            throw new IOException("Killer Instinct Gold (USA Rev B) was not found. Use a .z64, .v64, .n64 or Gold ZIP file.");
        }

        static bool IsGold(Stream stream) {
            var header = new byte[64];
            int read = 0, count;
            while (read < header.Length && (count = stream.Read(header, read, header.Length - read)) > 0) read += count;
            if (read < 64) return false;
            byte order = header[0];
            Normalize(header, order);
            if (System.Text.Encoding.ASCII.GetString(header, 32, 20).TrimEnd('\0', ' ') != "Killer Instinct Gold") return false;
            // Restrict reads to the supported cartridge size, including ZIP inputs.
            var data = new byte[12582912];
            Buffer.BlockCopy(header, 0, data, 0, 64);
            read = 64;
            while (read < data.Length && (count = stream.Read(data, read, data.Length - read)) > 0) read += count;
            if (read != data.Length || stream.ReadByte() != -1) return false;
            // The header was already normalized; normalize only the remaining words.
            Normalize(data, order, 64);
            using (var sha = SHA1.Create()) return BitConverter.ToString(sha.ComputeHash(data)).Replace("-", "").ToLowerInvariant() == "aaeb492b1e538af65a3544a97240675ef438a04f";
        }

        static void Normalize(byte[] bytes, byte order, int start = 0) {
            if (order == 0x37) for (int i = start; i + 1 < bytes.Length; i += 2) {byte a=bytes[i];bytes[i]=bytes[i+1];bytes[i+1]=a;}
            else if (order == 0x40) for (int i = start; i + 3 < bytes.Length; i += 4) {byte a=bytes[i];bytes[i]=bytes[i+3];bytes[i+3]=a;a=bytes[i+1];bytes[i+1]=bytes[i+2];bytes[i+2]=a;}
        }

        static string Hash(Stream stream) {
            using (var sha = SHA1.Create()) return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "").ToLowerInvariant();
        }
    }
}
