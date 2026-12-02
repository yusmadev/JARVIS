using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Jarvis.Core;

/// <summary>Clés d'API chiffrées avec DPAPI pour le compte Windows courant.</summary>
public sealed class SecretStore
{
    private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("jarvis.v2");
    private readonly string _path;
    private readonly Dictionary<string, string> _values = new();

    public SecretStore()
        : this(Path.Combine(AppConfig.Folder, "secrets.dat"))
    {
    }

    public SecretStore(string path)
    {
        _path = path;
        try
        {
            if (File.Exists(_path))
            {
                byte[] plain = ProtectedData.Unprotect(File.ReadAllBytes(_path), Entropy, DataProtectionScope.CurrentUser);
                var parsed = JsonSerializer.Deserialize<Dictionary<string, string>>(plain);
                if (parsed is not null)
                {
                    _values = parsed;
                }
            }
        }
        catch (Exception ex) when (ex is IOException or CryptographicException or JsonException or UnauthorizedAccessException)
        {
            // Secrets d'un autre compte Windows : on repart sans clé.
            _values.Clear();
        }
    }

    public string Get(string name) => _values.TryGetValue(name, out string? value) ? value : "";

    public bool Has(string name) => !string.IsNullOrWhiteSpace(Get(name));

    /// <summary>Noms des clés enregistrées (jamais leur valeur).</summary>
    public IReadOnlyCollection<string> Names => _values.Keys;

    public void Set(string name, string value)
    {
        string? directory = Path.GetDirectoryName(_path);
        if (!string.IsNullOrWhiteSpace(directory))
        {
            Directory.CreateDirectory(directory);
        }
        if (string.IsNullOrWhiteSpace(value))
        {
            _values.Remove(name);
        }
        else
        {
            _values[name] = value.Trim();
        }

        try
        {
            byte[] plain = JsonSerializer.SerializeToUtf8Bytes(_values);
            byte[] protectedBytes = ProtectedData.Protect(plain, Entropy, DataProtectionScope.CurrentUser);
            // Écriture atomique, comme la configuration : une coupure en cours
            // d'écriture ne doit pas laisser un fichier à moitié chiffré, qui
            // ferait perdre toutes les clés au lancement suivant.
            string temp = _path + ".tmp";
            if (File.Exists(_path))
            {
                File.Copy(_path, _path + ".avant", overwrite: true);
            }
            File.WriteAllBytes(temp, protectedBytes);
            File.Move(temp, _path, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or CryptographicException or UnauthorizedAccessException)
        {
            // Écriture impossible : la clé reste valable pour la session en cours.
        }
    }
}
