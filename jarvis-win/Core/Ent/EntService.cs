namespace Jarvis.Core.Ent;

/// <summary>
/// Point d'entrée de l'ENT pour l'interface : connexion, agenda de la semaine,
/// cahier de textes, avec un cache court pour ne pas marteler l'API.
/// </summary>
public sealed class EntService
{
    private readonly AppConfig _config;
    private static readonly TimeSpan CacheLifetime = TimeSpan.FromMinutes(10);
    private readonly Dictionary<string, (DateTimeOffset Until, object Value)> _cache = new();

    public EntService(AppConfig config, SecretStore secrets)
    {
        _config = config;
        Auth = new EntAuth(config, secrets);
        Client = new EntClient(Auth, _config);
    }

    public AppConfig Config => _config;

    public EntAuth Auth { get; }

    public EntClient Client { get; private set; }

    public bool Connected => Auth.Connected;

    public EntProfile? Profile { get; private set; }

    public string StudentName => _config.DisplayName;

    public event Action? Changed;

    public async Task<EntProfile> LoginAsync(string callbackUrl, CancellationToken token = default)
    {
        Profile = await Auth.CompleteLoginAsync(callbackUrl, token);
        Client = new EntClient(Auth, _config);
        _cache.Clear();
        Changed?.Invoke();
        return Profile;
    }

    /// <summary>Enregistre un profil obtenu par la fenêtre de connexion.</summary>
    public void AcceptLogin(EntProfile profile)
    {
        Profile = profile;
        Client ??= new EntClient(Auth, _config);
        _cache.Clear();
        Changed?.Invoke();
    }

    public async Task<EntProfile> EnsureProfileAsync(CancellationToken token = default)
    {
        if (Profile is not null)
        {
            return Profile;
        }
        if (!Auth.Connected)
        {
            throw new EntAuthException("Connecte-toi à Mon Bureau Numérique dans les réglages.");
        }
        Client ??= new EntClient(Auth, _config);
        Profile = await Auth.ResolveProfileAsync(token);
        Changed?.Invoke();
        return Profile;
    }

    public async Task<IReadOnlyList<EntDay>> WeekAsync(DateTime anyDayInWeek, bool force = false,
        CancellationToken token = default)
    {
        await EnsureProfileAsync(token);
        DateTime monday = anyDayInWeek.Date.AddDays(-(((int)anyDayInWeek.DayOfWeek + 6) % 7));
        string key = "week:" + monday.ToString("yyyy-MM-dd");
        if (!force && _cache.TryGetValue(key, out var hit) && hit.Until > DateTimeOffset.UtcNow)
        {
            return (IReadOnlyList<EntDay>)hit.Value;
        }
        IReadOnlyList<EntDay> days = await Client.AgendaAsync(
            DateOnly.FromDateTime(monday), DateOnly.FromDateTime(monday.AddDays(6)), token);
        _cache[key] = (DateTimeOffset.UtcNow + CacheLifetime, days);
        return days;
    }

    public async Task<IReadOnlyList<EntHomework>> HomeworkAsync(int days = 21, bool force = false,
        CancellationToken token = default)
    {
        await EnsureProfileAsync(token);
        string key = "homework:" + days;
        if (!force && _cache.TryGetValue(key, out var hit) && hit.Until > DateTimeOffset.UtcNow)
        {
            return (IReadOnlyList<EntHomework>)hit.Value;
        }
        IReadOnlyList<EntHomework> items = await Client.HomeworkAsync(days, token);
        _cache[key] = (DateTimeOffset.UtcNow + CacheLifetime, items);
        return items;
    }

    /// <summary>Notes publiées par l'ENT (évaluations).</summary>
    public async Task<IReadOnlyList<EntRecord>> EvaluationsAsync(CancellationToken token = default)
    {
        await EnsureProfileAsync(token);
        return await Client.EvaluationsAsync(token);
    }

    /// <summary>Absences et retards signalés par l'ENT.</summary>
    public async Task<IReadOnlyList<EntRecord>> AbsencesAsync(CancellationToken token = default)
    {
        await EnsureProfileAsync(token);
        return await Client.AbsencesAsync(token);
    }

    /// <summary>Coche un devoir sur l'ENT, puis vide le cache pour relire l'état réel.</summary>
    public async Task SetHomeworkDoneAsync(string id, bool done, CancellationToken token = default)
    {
        await EnsureProfileAsync(token);
        await Client.SetHomeworkDoneAsync(id, done, token);
        _cache.Clear();
    }

    public void Disconnect()
    {
        Auth.Logout();
        Profile = null;
        _cache.Clear();
        Changed?.Invoke();
    }
}
