using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;

namespace KIViewer
{
    internal sealed class MissingCompanion : IOException
    {
        internal readonly string FileName;
        internal MissingCompanion(string name) : base("Select the matching " + name + " to open this arcade game.") {
            FileName = name;
        }
    }

    // A folder can expose several games. A file selection is always exact, even
    // when the same directory contains other games or another copy of a ROM.
    internal sealed class RomFolder
    {
        internal readonly string Root;
        internal string SelectedFile { get; private set; }
        string companion;
        readonly string[] disks = new string[2];
        internal string Disk(int game) { return disks[game]; }
        internal byte[] GoldData { get; private set; }
        static readonly string[] Boots = { "ki-l15d.u98", "ki2-l14.u98" };
        static readonly string[] DiskHashes = { "81d833236e994528d1482979261401b198d1ca53", "e7c9291b4648eae0012ea0cc230731ed4987d1d5" };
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
                    // Legacy preferences are a single directory path. '|' cannot
                    // occur in a Windows path, including paths containing spaces.
                    var fields = saved.Split('|');
                    if (fields.Length == 3 && fields[0] == "file")
                        return RestoreFile(fields[1], fields[2].Length == 0 ? null : fields[2]);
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
                File.WriteAllText(temp, SelectedFile == null ? Root : "file|" + SelectedFile + "|" + companion);
                if (File.Exists(settingsFile)) File.Replace(temp, settingsFile, null);
                else File.Move(temp, settingsFile);
            } finally { if (File.Exists(temp)) File.Delete(temp); }
        }

        internal RomFolder Rescan() {
            return SelectedFile == null ? Scan(Root) : RestoreFile(SelectedFile, companion);
        }

        static RomFolder RestoreFile(string file, string other) {
            try { return OpenFile(file, other); }
            catch (Exception error) {
                if (!(error is IOException || error is InvalidDataException || error is UnauthorizedAccessException ||
                      error is NotSupportedException || error is ArgumentException)) throw;
                var missing = new RomFolder(Path.GetDirectoryName(file)) { SelectedFile = file, companion = other };
                for (int i = 0; i < 3; i++) missing.problems[i] = error.Message;
                return missing;
            }
        }

        internal static RomFolder OpenFile(string file, string other = null) {
            file = Path.GetFullPath(file);
            if (!File.Exists(file)) throw new IOException("Game file not found. Open its new location or reconnect the drive.");
            var result = new RomFolder(Path.GetDirectoryName(file)) {
                SelectedFile = file, companion = other == null ? null : Path.GetFullPath(other)
            };
            string extension = Path.GetExtension(file).ToLowerInvariant();
            int game = 2;
            if (extension == ".chd") {
                game = DiskGame(file);
                // A MAME disk normally lives one level below the ROM archive.
                var parent = Directory.GetParent(result.Root);
                if (parent != null && String.Equals(Path.GetFileName(result.Root), Library.Sets[game], StringComparison.OrdinalIgnoreCase))
                    result = new RomFolder(parent.FullName) { SelectedFile = file, companion = result.companion };
                result.FindArcade(game, result.companion, file);
            } else if (extension == ".zip") {
                using (var zip = ZipFile.OpenRead(file)) {
                    int boot = Array.FindIndex(Boots, name => zip.Entries.Any(e => String.Equals(e.Name, name, StringComparison.OrdinalIgnoreCase)));
                    int named = Array.FindIndex(Library.Sets, set => String.Equals(Path.GetFileNameWithoutExtension(file), set, StringComparison.OrdinalIgnoreCase));
                    if (boot >= 0) game = boot;
                    else if (named == 0 || named == 1) game = named;
                    else result.GoldData = ReadGold(zip);
                }
                if (game != 2) result.FindArcade(game, file, result.companion);
            } else if (IsCartridge(file)) {
                using (var stream = File.OpenRead(file)) result.GoldData = ReadGold(stream);
            } else throw new IOException("Choose a KI or KI2 ZIP or CHD, or a Gold .z64, .v64, .n64 or ZIP.");
            if (game == 2 && result.GoldData == null)
                throw new IOException("Unsupported game file. Choose a KI or KI2 ROM ZIP with its boot and sound ROMs, or Killer Instinct Gold (USA Rev B).");
            result.available[game] = true;
            for (int i = 0; i < 3; i++) if (i != game)
                result.problems[i] = "Open this game's file or choose a folder containing several games.";
            return result;
        }

        internal static RomFolder Scan(string path) {
            var result = new RomFolder(path);
            if (!Directory.Exists(result.Root)) {
                for (int i = 0; i < 3; i++) result.problems[i] = "Games folder not found. Open a game file or choose a folder in the inspector.";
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
                  catch (NotSupportedException error) { result.problems[i] = error.Message; }
                  catch (ArgumentException error) { result.problems[i] = error.Message; }
            }
            return result;
        }

        void FindArcade(int game, string archive = null, string disk = null) {
            string set = Library.Sets[game], sub = Path.Combine(Root, set);
            archive = archive ?? new[] {Path.Combine(Root, set + ".zip"), Path.Combine(sub, set + ".zip")}.FirstOrDefault(File.Exists);
            string boot = Boots[game];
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
                if (folder == null && SelectedFile != null) throw new MissingCompanion(set + ".zip");
                if (folder == null) throw new IOException("Missing " + set + ".zip (or extracted " + boot + ").");
                using (var stream = File.OpenRead(Path.Combine(folder, boot))) if (Hash(stream) != digest) throw new IOException("Unsupported " + boot + " revision.");
                if (sounds.Any(name => !File.Exists(Path.Combine(folder, name)) || new FileInfo(Path.Combine(folder, name)).Length != 524288))
                    throw new IOException("The " + set + " folder is missing sound ROMs.");
            }
            disk = disk ?? new[] {Path.Combine(sub, set + ".chd"), Path.Combine(Root, set + ".chd")}.FirstOrDefault(File.Exists);
            if (disk == null && SelectedFile != null) throw new MissingCompanion(set + ".chd");
            if (disk == null) throw new IOException("Missing " + set + "/" + set + ".chd or " + set + ".chd.");
            if (DiskGame(disk) != game) throw new IOException("The selected disk belongs to a different game. Choose " + set + ".chd.");
            disks[game] = disk;
        }

        static int DiskGame(string disk) {
            var header = new byte[124];
            using (var stream = File.OpenRead(disk)) {
                if (stream.Length <= 124 || stream.Read(header, 0, header.Length) != 124 || System.Text.Encoding.ASCII.GetString(header, 0, 8) != "MComprHD")
                    throw new IOException(Path.GetFileName(disk) + " is not a valid CHD.");
            }
            int offset = header[15] == 4 ? 48 : header[15] == 5 ? 84 : -1;
            int game = offset < 0 ? -1 : Array.IndexOf(DiskHashes, BitConverter.ToString(header, offset, 20).Replace("-", "").ToLowerInvariant());
            if (game < 0) throw new IOException("Unsupported disk revision in " + Path.GetFileName(disk) + ". Use the original KI or KI2 disk.");
            return game;
        }

        void FindGold() {
            foreach (string folder in new[] {Root, Path.Combine(Root, "kigold")}.Where(Directory.Exists)) {
                foreach (string file in Directory.GetFiles(folder).OrderBy(file => Path.GetFileName(file).IndexOf("gold", StringComparison.OrdinalIgnoreCase) >= 0 ? 0 : 1)) {
                    try {
                        if (IsCartridge(file)) {
                            using (var stream = File.OpenRead(file)) GoldData = ReadGold(stream);
                        } else if (Path.GetExtension(file).Equals(".zip", StringComparison.OrdinalIgnoreCase)) {
                            using (var zip = ZipFile.OpenRead(file)) GoldData = ReadGold(zip);
                        }
                        if (GoldData != null) return;
                    } catch (IOException) { } catch (InvalidDataException) { } catch (UnauthorizedAccessException) { } catch (NotSupportedException) { } catch (ArgumentException) { }
                }
            }
            throw new IOException("Killer Instinct Gold (USA Rev B) was not found. Use a .z64, .v64, .n64 or Gold ZIP file.");
        }

        static bool IsCartridge(string name) {
            string ext = Path.GetExtension(name).ToLowerInvariant();
            return ext == ".z64" || ext == ".v64" || ext == ".n64";
        }

        static byte[] ReadGold(ZipArchive zip) {
            foreach (var entry in zip.Entries.Where(e => e.Length == 12582912 && IsCartridge(e.Name))) {
                using (var stream = entry.Open()) {
                    var data = ReadGold(stream);
                    if (data != null) return data;
                }
            }
            return null;
        }

        static byte[] ReadGold(Stream stream) {
            var header = new byte[64];
            int read = 0, count;
            while (read < header.Length && (count = stream.Read(header, read, header.Length - read)) > 0) read += count;
            if (read < 64) return null;
            byte order = header[0];
            Normalize(header, order);
            if (System.Text.Encoding.ASCII.GetString(header, 32, 20).TrimEnd('\0', ' ') != "Killer Instinct Gold") return null;
            // Restrict reads to the supported cartridge size, including ZIP inputs.
            var data = new byte[12582912];
            Buffer.BlockCopy(header, 0, data, 0, 64);
            read = 64;
            while (read < data.Length && (count = stream.Read(data, read, data.Length - read)) > 0) read += count;
            if (read != data.Length || stream.ReadByte() != -1) return null;
            // The header was already normalized; normalize only the remaining words.
            Normalize(data, order, 64);
            using (var sha = SHA1.Create()) return BitConverter.ToString(sha.ComputeHash(data)).Replace("-", "").ToLowerInvariant() == "aaeb492b1e538af65a3544a97240675ef438a04f" ? data : null;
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
