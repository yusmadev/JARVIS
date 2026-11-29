using System.IO;
using System.Text.Json;

namespace Jarvis.Core;

/// <summary>Une fiche de révision : une question, une réponse, une échéance.</summary>
public sealed class RevisionCard
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Question { get; set; } = "";
    public string Answer { get; set; } = "";
    public string Subject { get; set; } = "";
    public DateTime Due { get; set; } = DateTime.Today;
    public int Step { get; set; }
    public int Lapses { get; set; }
}

/// <summary>
/// Les fiches, dans %APPDATA%\Jarvis\revision.json. Un « compris » avance
/// d'un cran (J+1, J+3, J+7, J+14, J+30), un « à revoir » ramène à demain.
/// </summary>
public sealed class RevisionStore
{
    private static readonly int[] Ladder = [1, 3, 7, 14, 30, 60];
    private readonly string _path;
    private readonly List<RevisionCard> _cards;

    public RevisionStore(string? folder = null)
    {
        folder = string.IsNullOrWhiteSpace(folder) ? AppConfig.Folder : folder;
        Directory.CreateDirectory(folder);
        _path = Path.Combine(folder, "revision.json");
        _cards = Load();
    }

    public IReadOnlyList<RevisionCard> Cards => _cards;

    public IReadOnlyList<RevisionCard> Due() => _cards
        .Where(card => card.Due.Date <= DateTime.Today)
        .OrderBy(card => card.Due)
        .ToList();

    public RevisionCard Add(string question, string answer, string subject = "")
    {
        var card = new RevisionCard
        {
            Question = question.Trim(),
            Answer = answer.Trim(),
            Subject = subject.Trim(),
            Due = DateTime.Today,
        };
        _cards.Add(card);
        Save();
        return card;
    }

    public void Grade(RevisionCard card, bool known)
    {
        if (known)
        {
            card.Step = Math.Min(card.Step + 1, Ladder.Length);
            // Premier « compris » : la fiche revient demain (J+1), puis J+3, J+7…
            card.Due = DateTime.Today.AddDays(Ladder[card.Step - 1]);
        }
        else
        {
            card.Step = 0;
            card.Lapses++;
            card.Due = DateTime.Today.AddDays(Ladder[0]);
        }
        Save();
    }

    public void Remove(RevisionCard card)
    {
        _cards.Remove(card);
        Save();
    }

    /// <summary>Le délai du prochain passage, tel qu'il est annoncé à l'élève.</summary>
    public string NextDelay(RevisionCard card) =>
        $"J+{Ladder[Math.Clamp(card.Step, 0, Ladder.Length - 1)]}";

    private List<RevisionCard> Load()
    {
        try
        {
            if (!File.Exists(_path))
            {
                return [];
            }
            return JsonSerializer.Deserialize<List<RevisionCard>>(File.ReadAllText(_path)) ?? [];
        }
        catch (Exception ex) when (ex is IOException or JsonException)
        {
            return [];
        }
    }

    private void Save()
    {
        try
        {
            File.WriteAllText(_path, JsonSerializer.Serialize(_cards,
                new JsonSerializerOptions { WriteIndented = true }));
        }
        catch (IOException)
        {
            // Un disque plein ne doit pas casser la session de travail.
        }
    }
}
