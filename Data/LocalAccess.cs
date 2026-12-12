using System.Security.Cryptography;
using System.Text.Json;

namespace Artesanal;

public sealed class LocalAccess(string directory)
{
    sealed record Credential(string User, byte[] Salt, byte[] Hash);
    readonly string path = Path.Combine(directory, "acesso-local.json");
    Credential? Read()
    {
        try
        {
            using var file = File.OpenRead(path);
            var value = JsonSerializer.Deserialize<Credential>(file);
            if (value == null || string.IsNullOrWhiteSpace(value.User) ||
                value.Salt?.Length != 16 || value.Hash?.Length != 32)
                throw new InvalidDataException("Arquivo de acesso local inválido.");
            return value;
        }
        catch (FileNotFoundException) { return null; }
        catch (DirectoryNotFoundException) { return null; }
        catch (JsonException ex) { throw new InvalidDataException("Arquivo de acesso local inválido.", ex); }
    }

    public bool Enabled => Read() != null;
    static byte[] Derive(string password, byte[] salt) =>
        Rfc2898DeriveBytes.Pbkdf2(password, salt, 210000, HashAlgorithmName.SHA256, 32);

    static bool Matches(Credential value, string user, string password) =>
        string.Equals(value.User, user.Trim(), StringComparison.OrdinalIgnoreCase) &&
        CryptographicOperations.FixedTimeEquals(value.Hash, Derive(password, value.Salt));

    public bool Accepts(string user, string password) =>
        Read() is Credential value && Matches(value, user, password);

    public void Save(string user, string password, string currentUser, string currentPassword)
    {
        var previous = Read();
        if (previous != null && !Matches(previous, currentUser, currentPassword))
            throw new InvalidOperationException("Login ou senha atual incorretos.");
        if (string.IsNullOrWhiteSpace(user) || string.IsNullOrWhiteSpace(password))
            throw new ArgumentException("Preencha o login e a senha.");
        var salt = RandomNumberGenerator.GetBytes(16);
        var value = new Credential(user.Trim(), salt, Derive(password, salt));
        Directory.CreateDirectory(directory);
        var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllBytes(temporary, JsonSerializer.SerializeToUtf8Bytes(value));
            File.Move(temporary, path, previous != null);
        }
        finally { File.Delete(temporary); }
    }

    public void Disable(string currentUser, string currentPassword)
    {
        if (!Accepts(currentUser, currentPassword))
            throw new InvalidOperationException("Login ou senha atual incorretos.");
        File.Delete(path);
    }
}
