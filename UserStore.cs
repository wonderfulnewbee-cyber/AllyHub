using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Security.Cryptography;

namespace AllyHub
{
    internal sealed class UserStore
    {
        [DataContract]
        private struct GameState
        {
            [DataMember] public bool Hidden;
            [DataMember] public bool Favorite;
            [DataMember] public long PlayedUtcTicks;
        }

        [DataContract]
        private sealed class Profile
        {
            [DataMember(IsRequired = true)] public int Version = 1;
            [DataMember(IsRequired = true)] public byte[] Salt;
            [DataMember(IsRequired = true)] public byte[] Hash;
            [DataMember(IsRequired = true)] public int Failures;
            [DataMember(IsRequired = true)] public long LockedUntilUtcTicks;
            [DataMember(IsRequired = true)] public Dictionary<string, GameState> Games = new Dictionary<string, GameState>();
            [DataMember(IsRequired = true)] public List<string> Paths = new List<string>();
            [DataMember(IsRequired = true)] public Dictionary<string, string> Options = new Dictionary<string, string>();
            // Installation directories and overlapping Steam AppIDs point to a persistent Steam identity.
            [DataMember(EmitDefaultValue = false)] public Dictionary<string, string> Owners = new Dictionary<string, string>();

            public Profile Copy()
            {
                Profile next = (Profile)MemberwiseClone();
                next.Games = new Dictionary<string, GameState>(Games);
                next.Paths = new List<string>(Paths);
                next.Options = new Dictionary<string, string>(Options);
                next.Owners = new Dictionary<string, string>(Owners);
                return next;
            }

            public bool Valid()
            {
                bool pinValid = Salt == null ? Hash == null && Failures == 0 && LockedUntilUtcTicks == 0
                    : Salt.Length == 16 && Hash != null && Hash.Length == 32;
                return Version == 1 && pinValid && Failures >= 0 && Failures < 5 &&
                    LockedUntilUtcTicks >= 0 && LockedUntilUtcTicks <= DateTime.MaxValue.Ticks &&
                    Games != null && Paths != null && Options != null &&
                    Games.All(g => !String.IsNullOrEmpty(g.Key) && g.Value.PlayedUtcTicks >= 0 &&
                        g.Value.PlayedUtcTicks <= DateTime.MaxValue.Ticks && (!g.Value.Hidden || Salt != null)) &&
                    Paths.All(p => !String.IsNullOrWhiteSpace(p)) && Options.All(o => o.Value != null);
            }
        }

        private readonly DataContractSerializer serializer = new DataContractSerializer(typeof(Profile));
        private readonly string profilePath;
        private Profile profile;

        public UserStore(string directory)
        {
            Directory.CreateDirectory(directory);
            profilePath = Path.Combine(Path.GetFullPath(directory), "profile.dat");
            byte[] encrypted;
            try { encrypted = File.ReadAllBytes(profilePath); }
            catch (FileNotFoundException) { profile = new Profile(); return; }
            try
            {
                byte[] data = ProtectedData.Unprotect(encrypted, null, DataProtectionScope.CurrentUser);
                try
                {
                    using (MemoryStream input = new MemoryStream(data, false))
                        profile = (Profile)serializer.ReadObject(input);
                }
                finally { Array.Clear(data, 0, data.Length); }
            }
            catch (CryptographicException ex) { throw new InvalidDataException("Cannot unlock the local profile.", ex); }
            catch (SerializationException ex) { throw new InvalidDataException("Cannot read the local profile.", ex); }
            if (profile == null || !profile.Valid()) throw new InvalidDataException("Invalid local profile.");
            if (profile.Owners == null) profile.Owners = new Dictionary<string, string>();
        }

        private void Save(Profile next)
        {
            byte[] encrypted;
            using (MemoryStream payload = new MemoryStream())
            {
                serializer.WriteObject(payload, next);
                byte[] data = payload.ToArray();
                try { encrypted = ProtectedData.Protect(data, null, DataProtectionScope.CurrentUser); }
                finally { Array.Clear(data, 0, data.Length); }
            }
            string temporary = profilePath + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                using (FileStream output = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    output.Write(encrypted, 0, encrypted.Length);
                    output.Flush(true);
                }
                if (File.Exists(profilePath)) File.Replace(temporary, profilePath, null);
                else File.Move(temporary, profilePath);
                // Publish only after the atomic disk operation succeeds.
                profile = next;
            }
            finally { if (File.Exists(temporary)) File.Delete(temporary); }
        }

        private static bool IsPin(string pin)
        {
            return pin != null && pin.Length == 6 && pin.All(c => c >= '0' && c <= '9');
        }

        private static byte[] Derive(string pin, byte[] salt)
        {
            using (Rfc2898DeriveBytes kdf = new Rfc2898DeriveBytes(pin, salt, 120000, HashAlgorithmName.SHA256))
                return kdf.GetBytes(32);
        }

        public bool HasPin { get { return profile.Hash != null; } }

        public void SetPin(string pin)
        {
            if (HasPin) throw new InvalidOperationException("A PIN already exists.");
            if (!IsPin(pin)) throw new ArgumentException("Enter six digits.", "pin");
            Profile next = profile.Copy();
            next.Salt = new byte[16];
            using (RandomNumberGenerator random = RandomNumberGenerator.Create()) random.GetBytes(next.Salt);
            next.Hash = Derive(pin, next.Salt);
            Save(next);
        }

        public int RetrySeconds
        {
            get
            {
                long remaining = profile.LockedUntilUtcTicks - DateTime.UtcNow.Ticks;
                return (int)Math.Min(Int32.MaxValue, Math.Max(0, Math.Ceiling((double)remaining / TimeSpan.TicksPerSecond)));
            }
        }

        public bool VerifyPin(string pin)
        {
            if (!HasPin || RetrySeconds > 0) return false;
            bool matched = false;
            if (IsPin(pin))
            {
                byte[] candidate = Derive(pin, profile.Salt);
                int difference = 0;
                for (int i = 0; i < candidate.Length; i++) difference |= candidate[i] ^ profile.Hash[i];
                Array.Clear(candidate, 0, candidate.Length);
                matched = difference == 0;
            }
            if (matched && profile.Failures == 0 && profile.LockedUntilUtcTicks == 0) return true;
            Profile next = profile.Copy();
            next.Failures = matched ? 0 : next.Failures + 1;
            next.LockedUntilUtcTicks = 0;
            if (next.Failures >= 5)
            {
                next.Failures = 0;
                next.LockedUntilUtcTicks = DateTime.UtcNow.AddSeconds(60).Ticks;
            }
            Save(next);
            return matched;
        }

        private static string SteamOwner(Dictionary<string, string> owners, string id)
        {
            string next;
            int remaining = owners.Count;
            while (owners.TryGetValue(id, out next))
            {
                if (remaining-- == 0 || String.IsNullOrEmpty(next)) throw new InvalidDataException("Invalid Steam game mapping.");
                id = next;
            }
            return id;
        }

        private static string ResolveId(Dictionary<string, string> owners, string id)
        {
            if (!id.StartsWith("local:", StringComparison.Ordinal)) return SteamOwner(owners, id);
            string path = id.Substring(6);
            string owner;
            try
            {
                for (string dir = Path.GetDirectoryName(path); !String.IsNullOrEmpty(dir); dir = Path.GetDirectoryName(dir))
                    if (owners.TryGetValue(dir.ToUpperInvariant(), out owner)) return SteamOwner(owners, owner);
            }
            catch (Exception ex) { if (!Catalog.Unavailable(ex)) throw; }
            return id;
        }

        public string CanonicalId(string id)
        {
            if (String.IsNullOrEmpty(id)) return id;
            return ResolveId(profile.Owners, id);
        }

        public bool HasUnlocatedHiddenSteam()
        {
            // A profile saved before directory tracking may only know a hidden AppID.
            var located = new HashSet<string>(profile.Owners.Values.Select(id => SteamOwner(profile.Owners, id)));
            uint appId;
            return profile.Games.Any(g => g.Value.Hidden && UInt32.TryParse(g.Key, out appId) && !located.Contains(g.Key));
        }

        public void RememberSteam(IEnumerable<Game> steam)
        {
            Profile next = null;
            foreach (Game game in steam)
            {
                uint appId;
                if (!game.IsSteam || !UInt32.TryParse(game.Id, out appId) || appId == 0 ||
                    String.IsNullOrEmpty(game.InstallDir)) continue;
                string dir = Path.GetFullPath(game.InstallDir).TrimEnd('\\', '/').ToUpperInvariant();
                Dictionary<string, string> owners = (next ?? profile).Owners;
                string previous;
                if (owners.TryGetValue(dir, out previous))
                {
                    string kept = SteamOwner(owners, previous);
                    string incoming = SteamOwner(owners, game.Id);
                    if (incoming == kept) continue;
                    // Shared or reused install directories cannot reliably identify the executable's original title.
                    if (next == null) next = profile.Copy();
                    next.Owners[incoming] = kept;
                }
                else
                {
                    if (next == null) next = profile.Copy();
                    next.Owners[dir] = game.Id;
                }
            }
            if (next == null) return;
            foreach (string file in profile.Paths)
            {
                string id = "local:" + Path.GetFullPath(file).ToUpperInvariant();
                string before = ResolveId(profile.Owners, id);
                string after = ResolveId(next.Owners, id);
                if (before == id || after == id) continue;
                before = SteamOwner(next.Owners, before);
                if (before != after) next.Owners[after] = before;
            }
            var merged = new Dictionary<string, GameState>();
            foreach (var pair in next.Games)
            {
                string id = ResolveId(next.Owners, pair.Key);
                GameState state;
                merged.TryGetValue(id, out state);
                state.Hidden |= pair.Value.Hidden;
                state.Favorite |= pair.Value.Favorite;
                state.PlayedUtcTicks = Math.Max(state.PlayedUtcTicks, pair.Value.PlayedUtcTicks);
                merged[id] = state;
            }
            next.Games = merged;
            Save(next);
        }

        private GameState GetGame(string id)
        {
            if (String.IsNullOrWhiteSpace(id)) throw new ArgumentException("Missing game ID.", "id");
            GameState game;
            profile.Games.TryGetValue(CanonicalId(id), out game);
            return game;
        }

        private void SaveGame(string id, GameState game)
        {
            Profile next = profile.Copy();
            id = CanonicalId(id);
            if (!game.Favorite && !game.Hidden && game.PlayedUtcTicks == 0) next.Games.Remove(id);
            else next.Games[id] = game;
            Save(next);
        }

        public bool IsHidden(string id) { return GetGame(id).Hidden; }

        public void Hide(string id)
        {
            if (!HasPin) throw new InvalidOperationException("Set a PIN before hiding a title.");
            GameState game = GetGame(id);
            if (game.Hidden) return;
            game.Hidden = true;
            SaveGame(id, game);
        }

        public void Unhide(string id)
        {
            GameState game = GetGame(id);
            if (!game.Hidden) return;
            game.Hidden = false;
            SaveGame(id, game);
        }

        public bool IsFavorite(string id) { return GetGame(id).Favorite; }

        public void ToggleFavorite(string id)
        {
            GameState game = GetGame(id);
            game.Favorite = !game.Favorite;
            SaveGame(id, game);
        }

        public DateTime LastPlayed(string id)
        {
            long ticks = GetGame(id).PlayedUtcTicks;
            return ticks == 0 ? DateTime.MinValue : new DateTime(ticks, DateTimeKind.Utc);
        }

        public void MarkPlayed(string id)
        {
            GameState game = GetGame(id);
            game.PlayedUtcTicks = DateTime.UtcNow.Ticks;
            SaveGame(id, game);
        }

        public List<string> LocalPaths() { return new List<string>(profile.Paths); }

        public void AddLocal(string path)
        {
            string fullPath = Path.GetFullPath(path);
            if (profile.Paths.Contains(fullPath, StringComparer.OrdinalIgnoreCase)) return;
            Profile next = profile.Copy();
            next.Paths.Add(fullPath);
            Save(next);
        }

        public string GetOption(string key, string fallback)
        {
            string value;
            return profile.Options.TryGetValue(key, out value) ? value : fallback;
        }

        public void SetOption(string key, string value)
        {
            if (value == null) throw new ArgumentNullException("value");
            if (GetOption(key, null) == value) return;
            Profile next = profile.Copy();
            next.Options[key] = value;
            Save(next);
        }
    }
}
