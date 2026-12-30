using System;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;

namespace TufMonitor.Services
{
    /// <summary>JSON via DataContractJsonSerializer (inclus dans .NET Framework). Écriture atomique, copie de secours si illisible.</summary>
    public static class JsonStore
    {
        private static readonly DataContractJsonSerializerSettings Settings = new DataContractJsonSerializerSettings
        {
            UseSimpleDictionaryFormat = true,
            EmitTypeInformation = EmitTypeInformation.Never,
            DateTimeFormat = new DateTimeFormat("yyyy-MM-ddTHH:mm:ss")
        };

        public static string Serialize<T>(T value)
        {
            using (var memory = new MemoryStream())
            {
                new DataContractJsonSerializer(typeof(T), Settings).WriteObject(memory, value);
                return Encoding.UTF8.GetString(memory.ToArray());
            }
        }

        public static T Deserialize<T>(string json)
        {
            using (var memory = new MemoryStream(Encoding.UTF8.GetBytes(json ?? string.Empty)))
                return (T)new DataContractJsonSerializer(typeof(T), Settings).ReadObject(memory);
        }

        public static T Load<T>(string path) where T : class, new()
        {
            try
            {
                if (File.Exists(path)) return Deserialize<T>(File.ReadAllText(path, Encoding.UTF8)) ?? new T();
            }
            catch (Exception ex)
            {
                AppLog.Error("Fichier illisible " + Path.GetFileName(path), ex);
                try { File.Copy(path, path + ".invalide", true); } catch { }
            }
            return new T();
        }

        public static void Save<T>(string path, T value)
        {
            string json = Serialize(value);
            string directory = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
            string temporary = path + ".tmp";
            File.WriteAllText(temporary, json, new UTF8Encoding(false));
            if (File.Exists(path)) File.Replace(temporary, path, null);
            else File.Move(temporary, path);
        }
    }
}
