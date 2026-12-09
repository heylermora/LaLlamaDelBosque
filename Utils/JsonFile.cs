using System.Text.Json;

namespace LaLlamaDelBosque.Utils
{
    public class JsonFile
    {
        public static T Read<T>(string filename, T t)
        {
            try
            {
                var path = Path.GetFullPath($"Data/{filename}.json");
                var jsonString = System.IO.File.ReadAllText(path);
                t = JsonSerializer.Deserialize<T>(jsonString) ?? t;
            }
            catch(Exception ex)
            {
                Console.WriteLine(ex.Message);
            }
            return t;
        }

        public static T ReadOrDefault<T>(string filename, T fallback)
        {
            try
            {
                return JsonSerializer.Deserialize<T>(File.ReadAllText(Path.Combine("Data", filename + ".json")))
                    ?? throw new JsonException($"Datos nulos en {filename}.json");
            }
            catch(FileNotFoundException)
            {
                return fallback;
            }
        }

        public static void WriteAtomically<T>(string filename, T value)
        {
            var path = Path.GetFullPath(Path.Combine("Data", filename + ".json"));
            var temporaryPath = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                var options = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write };
                if(!OperatingSystem.IsWindows())
                    options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
                using(var stream = new FileStream(temporaryPath, options))
                {
                    JsonSerializer.Serialize(stream, value);
                    stream.Flush(flushToDisk: true);
                }
                File.Move(temporaryPath, path, overwrite: true);
            }
            finally
            {
                File.Delete(temporaryPath);
            }
        }

        public static T Write<T>(string filename, T t)
        {
            try
            {
                var jsonString = JsonSerializer.Serialize(t) ?? "";
                var path = Path.GetFullPath($"Data/{filename}.json");
                System.IO.File.WriteAllText(path, jsonString);
                return t;
            }
            catch(Exception ex)
            {
                Console.WriteLine(ex.Message);
                return Activator.CreateInstance<T>();
            }

        }
    }
}
