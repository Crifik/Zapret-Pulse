using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

[assembly: AssemblyVersion("1.1.0.0")]
[assembly: AssemblyTitle("Zapret Pulse")]
[assembly: AssemblyProduct("Zapret Pulse")]

internal sealed class PulseUpdate
{
    internal const string Repository = "https://github.com/Crifik/Zapret-Pulse";
    internal const string Latest = "https://api.github.com/repos/Crifik/Zapret-Pulse/releases/latest";
    internal static readonly Version Current = typeof(PulseUpdate).Assembly.GetName().Version;
    internal static string Display { get { return Current.ToString(3); } }
    internal readonly Version Target;
    readonly string digest;
    readonly byte[] binary;

    PulseUpdate(Version target, string hash, byte[] bytes)
    {
        Target = target;
        digest = hash;
        binary = bytes;
    }

    static string Hash(byte[] bytes)
    {
        using (var sha = SHA256.Create())
            return "sha256:" + BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant();
    }

    internal static PulseUpdate Fetch(Func<string,int,byte[]> get)
    {
        string json = Encoding.UTF8.GetString(get(Latest, 2000000));
        var release = (Dictionary<string,object>)new JavaScriptSerializer().DeserializeObject(json);
        if ((bool)release["draft"] || (bool)release["prerelease"]) return null;
        string tag = (string)release["tag_name"];
        if (!Regex.IsMatch(tag, @"\Av?[0-9]{1,5}\.[0-9]{1,5}\.[0-9]{1,5}\z"))
            throw new InvalidDataException("Ожидается тег vX.Y.Z");
        Version target = new Version(tag.TrimStart('v') + ".0");
        if (target <= Current) return null;
        string url = Repository + "/releases/download/" + tag + "/ZapretPulse.exe";
        foreach (Dictionary<string,object> asset in (object[])release["assets"])
        {
            if ((string)asset["name"] != "ZapretPulse.exe" ||
                (string)asset["browser_download_url"] != url || (string)asset["state"] != "uploaded") continue;
            string hash = asset.ContainsKey("digest") ? asset["digest"] as string : null;
            if (hash == null || !Regex.IsMatch(hash, @"\Asha256:[0-9a-f]{64}\z"))
                throw new InvalidDataException("GitHub не предоставил SHA-256");
            const int limit = 32 * 1024 * 1024;
            long size = Convert.ToInt64(asset["size"]);
            if (size <= 0 || size > limit) throw new InvalidDataException("Недопустимый размер EXE");
            byte[] data = get(url, limit);
            if (data.Length != size || Hash(data) != hash)
                throw new InvalidDataException("Размер или SHA-256 не совпадает");
            return new PulseUpdate(target, hash, data);
        }
        throw new InvalidDataException("В релизе нет ZapretPulse.exe");
    }

    // Only the GUI calls this, after its worker has stopped. No separate updater process.
    internal void Install(string exe)
    {
        string stage = exe + "." + Guid.NewGuid().ToString("N") + ".tmp";
        string backup = exe + ".previous";
        try
        {
            using (var stream = new FileStream(stage, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                stream.Write(binary, 0, binary.Length);
                stream.Flush(true);
            }
            using (var guard = new FileStream(stage, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete))
            {
                if (Hash(File.ReadAllBytes(stage)) != digest) throw new InvalidDataException("Ошибка проверки EXE");
                var candidate = AssemblyName.GetAssemblyName(stage);
                var installed = AssemblyName.GetAssemblyName(exe);
                if (candidate.Name != "ZapretPulse" || candidate.Version != Target)
                    throw new InvalidDataException("Имя или версия EXE не соответствует релизу");
                if (installed.Name != "ZapretPulse" || installed.Version != Current)
                    throw new IOException("Запущенный файл уже заменён");
                if (File.Exists(backup) && (File.GetAttributes(backup) & FileAttributes.ReparsePoint) != 0)
                    throw new IOException("Недопустимый путь резервной копии");

            }
            File.Replace(stage, exe, backup);
        }
        finally
        {
            try { if (File.Exists(stage)) File.Delete(stage); } catch (IOException) {}
        }
    }
}

