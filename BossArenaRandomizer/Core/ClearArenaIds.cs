using System.Collections.Generic;
using System.IO;
using System.Text.Json;

namespace BossArenaRandomizer.Core
{
    public static class ClearArenaIds
    {
        private const string FileName = "ClearArenaIds.json";
        public static IReadOnlyCollection<string> Load()
        {
            return LoadCore();
        }

        private static IReadOnlyCollection<string> LoadCore()
        {
            string path = ResolveDataPath();
            string json = File.ReadAllText(path);
            return JsonSerializer.Deserialize<List<string>>(json)
                ?? throw new InvalidDataException($"{FileName} must contain a JSON array of IDs.");
        }

        // Also used for BAR's other files in the Data folder, such as NpcFightEnemies.json
        internal static string ResolveDataPath(string fileName = FileName)
        {
            foreach (var root in GetDataRoots())
            {
                string candidate = Path.Combine(root, "Data", fileName);
                if (File.Exists(candidate))
                    return candidate;
            }

            throw new FileNotFoundException($"{fileName} not found. Expected Data\\{fileName}.");
        }

        private static IEnumerable<string> GetDataRoots()
        {
            yield return AppContext.BaseDirectory;
            yield return Directory.GetCurrentDirectory();

            var current = new DirectoryInfo(AppContext.BaseDirectory);
            while (current != null)
            {
                if (File.Exists(Path.Combine(current.FullName, "BossArenaRandomizer.csproj")))
                {
                    yield return current.FullName;
                    yield break;
                }

                current = current.Parent;
            }
        }
    }
}
