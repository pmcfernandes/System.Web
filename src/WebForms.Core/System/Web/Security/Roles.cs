using System.Text.Json;

namespace System.Web.Security;

/// <summary>
/// Simple file-backed role store (App_Data/roles.json): user name → roles.
/// Mirrors the classic <c>System.Web.Security.Roles</c> static class.
/// </summary>
public static class Roles
{
    private static readonly object Sync = new();

    /// <summary>Custom store path (defaults to App_Data/roles.json).</summary>
    public static string StoreFilePath { get; set; }

    private static string StorePath =>
        !string.IsNullOrEmpty(StoreFilePath) ? StoreFilePath
        : HttpContext.Current?.Server.MapPath("~/App_Data/roles.json")
        ?? (string.IsNullOrEmpty(WebFormsEnvironment.SiteRootPath)
            ? Path.Combine(AppContext.BaseDirectory, "roles.json")
            : Path.Combine(WebFormsEnvironment.SiteRootPath, "App_Data", "roles.json"));

    private static Dictionary<string, List<string>> Load()
    {
        try
        {
            if (File.Exists(StorePath))
                return JsonSerializer.Deserialize<Dictionary<string, List<string>>>(
                           File.ReadAllText(StorePath))
                       ?? new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        }
        catch (Exception ex) when (ex is JsonException or IOException)
        {
            // Corrupt store: start fresh.
        }

        return new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
    }

    private static void Save(Dictionary<string, List<string>> users)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(StorePath) ?? ".");
        File.WriteAllText(StorePath, JsonSerializer.Serialize(users, new JsonSerializerOptions { WriteIndented = true }));
    }

    public static string[] GetRolesForUser(string userName)
    {
        lock (Sync)
        {
            return Load().TryGetValue(userName, out var roles)
                ? roles.ToArray()
                : Array.Empty<string>();
        }
    }

    public static bool IsUserInRole(string userName, string roleName) =>
        GetRolesForUser(userName).Contains(roleName, StringComparer.OrdinalIgnoreCase);

    public static void AddUserToRole(string userName, string roleName)
    {
        lock (Sync)
        {
            var users = Load();
            if (!users.TryGetValue(userName, out var roles))
                users[userName] = roles = new List<string>();

            if (!roles.Contains(roleName, StringComparer.OrdinalIgnoreCase))
                roles.Add(roleName);
            Save(users);
        }
    }

    public static void RemoveUserFromRole(string userName, string roleName)
    {
        lock (Sync)
        {
            var users = Load();
            if (users.TryGetValue(userName, out var roles))
            {
                roles.RemoveAll(r => string.Equals(r, roleName, StringComparison.OrdinalIgnoreCase));
                Save(users);
            }
        }
    }

    public static void CreateRole(string roleName)
    {
        // Roles exist implicitly when assigned; kept for API compatibility.
    }

    public static bool RoleExists(string roleName)
    {
        lock (Sync)
        {
            return Load().Values.Any(roles => roles.Contains(roleName, StringComparer.OrdinalIgnoreCase));
        }
    }

    public static bool DeleteRole(string roleName)
    {
        lock (Sync)
        {
            var users = Load();
            var removed = false;
            foreach (var roles in users.Values)
                removed |= roles.RemoveAll(r => string.Equals(r, roleName, StringComparison.OrdinalIgnoreCase)) > 0;
            if (removed) Save(users);
            return removed;
        }
    }
}
