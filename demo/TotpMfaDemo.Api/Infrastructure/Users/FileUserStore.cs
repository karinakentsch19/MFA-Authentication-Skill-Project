using System.Text.Json;
using TotpMfaDemo.Api.Features.Auth;

namespace TotpMfaDemo.Api.Infrastructure.Users;

public sealed class FileUserStore : IUserStore
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };
    private readonly object _gate = new();
    private readonly string _filePath;
    private readonly Dictionary<string, DemoUser> _usersByEmail;
    private readonly Dictionary<Guid, DemoUser> _usersById;

    public FileUserStore(string filePath)
    {
        _filePath = Path.GetFullPath(filePath);
        Directory.CreateDirectory(Path.GetDirectoryName(_filePath)!);

        var savedUsers = File.Exists(_filePath)
            ? JsonSerializer.Deserialize<List<StoredUser>>(File.ReadAllText(_filePath), JsonOptions) ?? []
            : [];
        var users = savedUsers.Select(saved => new DemoUser
        {
            Id = saved.Id,
            Email = saved.Email,
            PasswordHash = saved.PasswordHash,
            PendingTotpSecret = saved.PendingTotpSecret,
            TotpSecret = saved.TotpSecret,
            LastTotpStep = saved.LastTotpStep
        }).ToArray();

        _usersByEmail = users.ToDictionary(user => user.Email, StringComparer.Ordinal);
        _usersById = users.ToDictionary(user => user.Id);
    }

    public bool TryAdd(DemoUser user)
    {
        lock (_gate)
        {
            if (_usersByEmail.ContainsKey(user.Email)) return false;
            _usersByEmail.Add(user.Email, user);
            _usersById.Add(user.Id, user);
            try
            {
                Persist();
                return true;
            }
            catch
            {
                _usersByEmail.Remove(user.Email);
                _usersById.Remove(user.Id);
                throw;
            }
        }
    }

    public void SaveChanges(DemoUser user)
    {
        lock (_gate)
        {
            if (!_usersById.TryGetValue(user.Id, out var stored) || !ReferenceEquals(stored, user))
                throw new InvalidOperationException("Cannot save a user that is not in this store.");
            Persist();
        }
    }

    public DemoUser? FindByEmail(string email)
    {
        lock (_gate) return _usersByEmail.GetValueOrDefault(email);
    }

    public DemoUser? FindById(Guid id)
    {
        lock (_gate) return _usersById.GetValueOrDefault(id);
    }

    private void Persist()
    {
        var snapshot = _usersById.Values.Select(user => new StoredUser
        {
            Id = user.Id,
            Email = user.Email,
            PasswordHash = user.PasswordHash,
            PendingTotpSecret = user.PendingTotpSecret,
            TotpSecret = user.TotpSecret,
            LastTotpStep = user.LastTotpStep
        }).ToArray();

        var json = JsonSerializer.Serialize(snapshot, JsonOptions);
        var temporaryPath = $"{_filePath}.{Guid.NewGuid():N}.tmp";
        try
        {
            File.WriteAllText(temporaryPath, json);
            File.Move(temporaryPath, _filePath, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporaryPath)) File.Delete(temporaryPath);
        }
    }

    private sealed class StoredUser
    {
        public Guid Id { get; init; }
        public string Email { get; init; } = string.Empty;
        public string PasswordHash { get; init; } = string.Empty;
        public string? PendingTotpSecret { get; init; }
        public string? TotpSecret { get; init; }
        public long LastTotpStep { get; init; } = -1;
    }
}
