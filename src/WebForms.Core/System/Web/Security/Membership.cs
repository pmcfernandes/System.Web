using System.Text.Json;

namespace System.Web.Security;

/// <summary>A membership user record.</summary>
public class MembershipUser
{
    public string UserName { get; set; }
    public string Email { get; set; }
}

/// <summary>
/// Simple file-backed membership store (App_Data/users.json), the equivalent
/// of the classic membership provider for small applications.
/// </summary>
public static class Membership
{
    private sealed class UserRecord
    {
        public string Password { get; set; }
        public string Email { get; set; }
    }

    private static readonly object Sync = new();

    /// <summary>Custom store path (defaults to App_Data/users.json).</summary>
    public static string StoreFilePath { get; set; }

    private static string StorePath =>
        !string.IsNullOrEmpty(StoreFilePath) ? StoreFilePath
        : HttpContext.Current?.Server.MapPath("~/App_Data/users.json")
        ?? (string.IsNullOrEmpty(WebFormsEnvironment.SiteRootPath)
            ? Path.Combine(AppContext.BaseDirectory, "users.json")
            : Path.Combine(WebFormsEnvironment.SiteRootPath, "App_Data", "users.json"));

    private static Dictionary<string, UserRecord> Load()
    {
        try
        {
            if (File.Exists(StorePath))
                return JsonSerializer.Deserialize<Dictionary<string, UserRecord>>(File.ReadAllText(StorePath))
                       ?? new Dictionary<string, UserRecord>(StringComparer.OrdinalIgnoreCase);
        }
        catch (Exception ex) when (ex is JsonException or IOException)
        {
            // Corrupt store: start fresh.
        }

        return new Dictionary<string, UserRecord>(StringComparer.OrdinalIgnoreCase);
    }

    private static void Save(Dictionary<string, UserRecord> users) =>
        File.WriteAllText(StorePath, JsonSerializer.Serialize(users, new JsonSerializerOptions { WriteIndented = true }));

    /// <summary>Validates user credentials.</summary>
    public static bool ValidateUser(string userName, string password)
    {
        if (string.IsNullOrEmpty(userName)) return false;
        lock (Sync)
        {
            return Load().TryGetValue(userName, out var user) && user.Password == password;
        }
    }

    /// <summary>Creates a user; returns null when the user name already exists.</summary>
    public static MembershipUser CreateUser(string userName, string password, string email)
    {
        if (string.IsNullOrEmpty(userName) || string.IsNullOrEmpty(password))
            throw new ArgumentException("User name and password are required.");

        lock (Sync)
        {
            var users = Load();
            if (users.ContainsKey(userName)) return null;

            users[userName] = new UserRecord { Password = password, Email = email ?? "" };
            Directory.CreateDirectory(Path.GetDirectoryName(StorePath) ?? ".");
            Save(users);
        }

        return new MembershipUser { UserName = userName, Email = email ?? "" };
    }

    public static bool UserExists(string userName)
    {
        lock (Sync)
        {
            return Load().ContainsKey(userName);
        }
    }

    public static bool DeleteUser(string userName)
    {
        lock (Sync)
        {
            var users = Load();
            if (!users.Remove(userName)) return false;
            Save(users);
            return true;
        }
    }
}
