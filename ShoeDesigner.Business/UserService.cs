using System.Security.Cryptography;
using ShoeDesigner.Data;

namespace ShoeDesigner.Business;

public static class PasswordHasher
{
    private const int Iterations = 210_000;

    public static string Hash(string password)
    {
        var salt = RandomNumberGenerator.GetBytes(16);
        return $"{Convert.ToBase64String(salt)}.{Convert.ToBase64String(Derive(password, salt))}";
    }

    public static bool Verify(string password, string stored)
    {
        var parts = stored.Split('.');
        return parts.Length == 2 && CryptographicOperations.FixedTimeEquals(
            Derive(password, Convert.FromBase64String(parts[0])), Convert.FromBase64String(parts[1]));
    }

    private static byte[] Derive(string password, byte[] salt) =>
        Rfc2898DeriveBytes.Pbkdf2(password, salt, Iterations, HashAlgorithmName.SHA512, 32);
}

public interface IUserService
{
    Task EnsureAdminAsync();
    Task<User?> AuthenticateAsync(string? username, string? password);
    Task<User?> FindAsync(Guid id);
    Task<List<User>> ListAsync();
    Task<User> AddAsync(string? username, string? password);
    Task<User> UpdateAsync(Guid id, string? username, string? password);
    Task DeleteAsync(Guid id);
}

public class UserService(IRepository<User> users) : IUserService
{
    private const string AdminName = "admin";

    public Task EnsureAdminAsync() => users.ChangeAsync(list =>
    {
        if (!list.Any(u => u.Role == Role.Admin))
            list.Add(new User { Id = Guid.NewGuid(), Username = AdminName, PasswordHash = PasswordHasher.Hash("1"), Role = Role.Admin });
        return true;
    });

    public async Task<User?> AuthenticateAsync(string? username, string? password)
    {
        if (username is null || password is null) return null;
        var user = (await users.GetAllAsync()).FirstOrDefault(u => Same(u.Username, username));
        return user is not null && PasswordHasher.Verify(password, user.PasswordHash) ? user : null;
    }

    public async Task<User?> FindAsync(Guid id) => (await users.GetAllAsync()).FirstOrDefault(u => u.Id == id);

    public Task<List<User>> ListAsync() => users.GetAllAsync();

    public Task<User> AddAsync(string? username, string? password)
    {
        var name = ValidName(username);
        var user = new User { Id = Guid.NewGuid(), Username = name, PasswordHash = PasswordHasher.Hash(ValidPassword(password)), Role = Role.User };
        return users.ChangeAsync(list =>
        {
            if (list.Any(u => Same(u.Username, name))) throw new DuplicateException("The username is taken.");
            list.Add(user);
            return user;
        });
    }

    public Task<User> UpdateAsync(Guid id, string? username, string? password)
    {
        var name = ValidName(username);
        var hash = string.IsNullOrEmpty(password) ? null : PasswordHasher.Hash(ValidPassword(password));
        return users.ChangeAsync(list =>
        {
            var user = Editable(list, id);
            if (list.Any(u => u.Id != id && Same(u.Username, name))) throw new DuplicateException("The username is taken.");
            user.Username = name;
            if (hash is not null) user.PasswordHash = hash;
            return user;
        });
    }

    public Task DeleteAsync(Guid id) => users.ChangeAsync(list => list.Remove(Editable(list, id)));

    private static User Editable(List<User> list, Guid id)
    {
        var user = list.FirstOrDefault(u => u.Id == id) ?? throw new NotFoundException("User not found.");
        return user.Role == Role.Admin ? throw new ForbiddenException("The administrator cannot be changed or deleted.") : user;
    }

    private static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    private static string ValidName(string? name)
    {
        name = name?.Trim();
        return name is { Length: >= 3 and <= 50 } ? name : throw new ValidationException("Username must be 3 to 50 characters.");
    }

    private static string ValidPassword(string? password) =>
        password is { Length: >= 6 and <= 128 } ? password : throw new ValidationException("Password must be 6 to 128 characters.");
}
