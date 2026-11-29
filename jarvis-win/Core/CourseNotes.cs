using System.IO;
using System.IO.Compression;
using System.Net;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Jarvis.Core;

/// <summary>Un cours déposé par l'élève : le fichier d'origine et son texte lisible.</summary>
public sealed record CourseDocument(string Id, string Name, string Subject, DateTimeOffset Added, int Characters)
{
    /// <summary>« Mathématiques — chapitre 3.docx », ou le seul nom sans matière.</summary>
    public string Label => Subject.Length > 0 ? Subject + " — " + Name : Name;
}

/// <summary>
/// Le dépôt de cours : l'élève choisit un fichier, Jarvis en garde une copie
/// et son texte, puis retrouve le passage qui répond à une question. Aucun
/// service externe : tout reste dans le dossier de données de Jarvis.
/// </summary>
public sealed class CourseNotes
{
    /// <summary>Ce que l'élève peut déposer, en une phrase.</summary>
    public const string SupportedLabel =
        "un fichier texte (.txt), Markdown (.md), Word (.docx), PDF (.pdf) ou une photo (.png, .jpg, .webp, .bmp, .tif)";

    private static readonly string[] Allowed =
        [".txt", ".md", ".docx", ".pdf", ".png", ".jpg", ".jpeg", ".webp", ".bmp", ".tif", ".tiff"];

    private static readonly string[] Images =
        [".png", ".jpg", ".jpeg", ".webp", ".bmp", ".tif", ".tiff"];

    private static readonly Regex Tags = new("<[^>]+>", RegexOptions.Compiled);

    private static readonly Regex BlankLines = new(@"\n{3,}", RegexOptions.Compiled);

    private readonly string _root;

    private readonly string _index;

    private readonly ICourseOcr? _ocr;

    private List<CourseDocument> _documents;

    public CourseNotes(string? root = null, ICourseOcr? ocr = null)
    {
        _root = string.IsNullOrWhiteSpace(root) ? Path.Combine(AppConfig.Folder, "cours") : root;
        _index = Path.Combine(_root, "index.json");
        _ocr = ocr ?? new WindowsCourseOcr();
        _documents = Load();
    }

    public string Root => _root;

    public IReadOnlyList<CourseDocument> Documents => _documents;

    public static bool Supported(string path) =>
        Allowed.Contains(Path.GetExtension(path ?? "").ToLowerInvariant());

    /// <summary>
    /// Copie le fichier dans le dépôt, en extrait le texte et l'ajoute à
    /// l'index. Un fichier illisible ne laisse rien derrière lui.
    /// </summary>
    public CourseDocument Add(string path, string subject = "", DateTimeOffset? added = null)
    {
        string extension = Path.GetExtension(path ?? "").ToLowerInvariant();
        if (!Allowed.Contains(extension))
        {
            throw new InvalidOperationException(
                (extension.Length == 0 ? "Ce fichier n'a pas d'extension" : "Le format " + extension + " n'est pas lu") +
                ". Dépose " + SupportedLabel + ".");
        }

        if (Images.Contains(extension))
        {
            throw new InvalidOperationException("Une photo se lit avec AddAsync (OCR).");
        }

        string text = ExtractText(path);
        if (text.Trim().Length == 0)
        {
            throw new InvalidOperationException("Ce document ne contient pas de texte lisible.");
        }
        return Store(path, extension, text, subject, added);
    }

    /// <summary>
    /// Dépose un document, photo comprise : l'OCR de Windows en tire le texte.
    /// Sans module de langue installé, l'erreur le dit au lieu d'ajouter une
    /// photo muette.
    /// </summary>
    public async Task<CourseDocument> AddAsync(string path, string subject = "",
        DateTimeOffset? added = null, CancellationToken token = default)
    {
        string extension = Path.GetExtension(path ?? "").ToLowerInvariant();
        if (!Images.Contains(extension))
        {
            return Add(path, subject, added);
        }

        string text;
        try
        {
            text = _ocr is null ? "" : await _ocr.ReadAsync(path, token);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            // Le décodeur WinRT ne laisse passer que des exceptions système ;
            // l'élève, lui, doit lire une phrase utile.
            throw new InvalidOperationException(
                "Image illisible : fichier corrompu ou format non pris en charge (" + ex.Message + ").", ex);
        }
        if (string.IsNullOrWhiteSpace(text))
        {
            throw new InvalidOperationException(
                "Aucun texte reconnu sur cette photo. Cadre la page, évite le flou, et vérifie "
                + "que le français est installé pour l'OCR de Windows (Paramètres → Heure et langue).");
        }
        return Store(path, extension, text, subject, added);
    }

    /// <summary>Copie le fichier et son texte, puis l'inscrit dans l'index.</summary>
    private CourseDocument Store(string path, string extension, string text, string subject,
        DateTimeOffset? added)
    {
        string id = Guid.NewGuid().ToString("N");
        string folder = Path.Combine(_root, id);
        Directory.CreateDirectory(folder);
        string original = Path.Combine(folder, "document" + extension);
        File.Copy(path, original, overwrite: true);
        File.WriteAllText(Path.Combine(folder, "texte.txt"), text, new UTF8Encoding(false));
        var document = new CourseDocument(id, Path.GetFileName(path), (subject ?? "").Trim(),
            added ?? DateTimeOffset.Now, text.Length);
        _documents.Add(document);
        Save();
        return document;
    }

    public void Remove(string id)
    {
        CourseDocument? document = _documents.FirstOrDefault(item => item.Id == id);
        if (document is null)
        {
            return;
        }
        _documents.Remove(document);
        Save();
        try
        {
            string folder = Path.Combine(_root, document.Id);
            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, recursive: true);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // L'index fait foi : un dossier resté sur le disque ne réapparaîtra pas.
        }
    }

    /// <summary>
    /// Les passages qui parlent de la question. Le nom du cours accompagne
    /// chaque extrait pour que l'élève sache d'où il vient.
    /// </summary>
    public string Search(string query, string course = "")
    {
        query = (query ?? "").Trim();
        if (query.Length == 0)
        {
            return "Précise ce que tu cherches dans les cours déposés.";
        }
        HashSet<string> wanted = Stems(query);
        if (wanted.Count == 0)
        {
            return "Précise un mot à chercher dans les cours déposés.";
        }

        string filter = Fold(course ?? "");
        var hits = new List<(double Score, string Label, string Excerpt)>();
        foreach (CourseDocument document in _documents)
        {
            if (filter.Length > 0 &&
                !Fold(document.Label).Contains(filter, StringComparison.Ordinal) &&
                !Fold(document.Subject).Contains(filter, StringComparison.Ordinal))
            {
                continue;
            }
            string text = TextOf(document);
            if (text.Length == 0)
            {
                continue;
            }
            // Un PDF stocke ses pages séparées par un saut de page : la citation
            // donne alors le fichier et la page, comme une référence de cours.
            bool paged = document.Name.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase);
            string[] chunks = paged ? text.Split('\f') : [text];
            for (int page = 0; page < chunks.Length; page++)
            {
                string label = paged ? $"{document.Label} (page {page + 1})" : document.Label;
                foreach (string paragraph in Paragraphs(chunks[page]))
                {
                    string folded = Fold(paragraph);
                    int score = wanted.Count(stem => folded.Contains(stem, StringComparison.Ordinal));
                    if (score > 0)
                    {
                        // À score égal, un passage court est plus précis qu'un pavé.
                        hits.Add((score + Math.Min(paragraph.Length, 400) / 4000.0, label, paragraph));
                    }
                }
            }
        }

        if (hits.Count == 0)
        {
            return filter.Length == 0
                ? "Aucun passage des cours déposés ne parle de « " + query + " »."
                : "Aucun passage de « " + (course ?? "").Trim() + " » ne parle de « " + query + " ».";
        }

        var result = new StringBuilder("Passages des cours déposés :\n");
        foreach ((double _, string label, string excerpt) in hits.OrderByDescending(hit => hit.Score).Take(5))
        {
            string shown = excerpt.Length > 600 ? excerpt[..597] + "…" : excerpt;
            result.AppendLine("- " + label + " : " + shown);
        }
        return result.ToString();
    }

    /// <summary>Le texte d'un fichier déposé : texte brut, Markdown ou Word.</summary>
    public static string ExtractText(string path)
    {
        string extension = Path.GetExtension(path ?? "").ToLowerInvariant();
        return extension switch
        {
            ".txt" or ".md" => File.ReadAllText(path),
            ".docx" => Docx(path),
            ".pdf" => PdfText.Extract(path),
            _ when Images.Contains(extension) =>
                throw new InvalidOperationException("Une photo se lit avec AddAsync (OCR)."),
            _ => throw new InvalidOperationException(
                "Dépose " + SupportedLabel + " : le format " +
                (extension.Length == 0 ? "sans extension" : extension) + " n'est pas lu."),
        };
    }

    /// <summary>
    /// Word est une archive : le texte est dans <c>word/document.xml</c>.
    /// Les balises de paragraphe deviennent des sauts de ligne, le reste
    /// disparaît — styles, images et champs compris.
    /// </summary>
    private static string Docx(string path)
    {
        using ZipArchive archive = ZipFile.OpenRead(path);
        ZipArchiveEntry? entry = archive.GetEntry("word/document.xml");
        if (entry is null)
        {
            throw new InvalidOperationException("Ce fichier Word ne contient pas de texte lisible.");
        }
        using Stream stream = entry.Open();
        using var reader = new StreamReader(stream, Encoding.UTF8);
        string xml = reader.ReadToEnd();
        string text = xml
            .Replace("<w:br/>", "\n")
            .Replace("<w:br />", "\n")
            .Replace("<w:tab/>", "\t")
            .Replace("<w:tab />", "\t")
            .Replace("</w:p>", "\n\n");
        text = Tags.Replace(text, "");
        text = WebUtility.HtmlDecode(text);
        return BlankLines.Replace(text.Trim(), "\n\n");
    }

    private string TextOf(CourseDocument document)
    {
        try
        {
            return File.ReadAllText(Path.Combine(_root, document.Id, "texte.txt"));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return "";
        }
    }

    /// <summary>Des blocs assez courts pour être cités sans noyer la réponse.</summary>
    private static IEnumerable<string> Paragraphs(string text)
    {
        foreach (string block in text.Replace("\r\n", "\n").Replace('\r', '\n')
                     .Split("\n\n", StringSplitOptions.RemoveEmptyEntries))
        {
            string trimmed = block.Trim();
            if (trimmed.Length == 0)
            {
                continue;
            }
            if (trimmed.Length <= 700)
            {
                yield return trimmed;
                continue;
            }
            for (int start = 0; start < trimmed.Length; start += 600)
            {
                yield return trimmed.Substring(start, Math.Min(700, trimmed.Length - start)).Trim();
            }
        }
    }

    private List<CourseDocument> Load()
    {
        try
        {
            if (!File.Exists(_index))
            {
                return [];
            }
            return JsonSerializer.Deserialize<List<CourseDocument>>(File.ReadAllText(_index)) ?? [];
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            // Index abîmé : on repart d'une liste vide plutôt que de perdre l'accès aux réglages.
            return [];
        }
    }

    private void Save()
    {
        try
        {
            Directory.CreateDirectory(_root);
            File.WriteAllText(_index,
                JsonSerializer.Serialize(_documents, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Disque plein ou dossier protégé : le document reste lisible dans la session.
        }
    }

    private static HashSet<string> Stems(string text)
    {
        string[] stop =
        [
            "le", "la", "les", "de", "des", "du", "un", "une", "mon", "ma", "mes",
            "pour", "sur", "en", "et", "au", "aux", "dans", "avec", "ce", "cette",
            "que", "qui", "quoi", "est", "sont", "the", "and",
        ];
        var stems = new HashSet<string>(StringComparer.Ordinal);
        foreach (string word in Fold(text).Split(
                     [' ', '-', '_', '\'', '’', '.', ',', ':', ';', '!', '?', '(', ')', '/', '\n', '\t'],
                     StringSplitOptions.RemoveEmptyEntries))
        {
            if (word.Length < 3 || stop.Contains(word))
            {
                continue;
            }
            stems.Add(word.Length <= 5 ? word : word[..5]);
        }
        return stems;
    }

    /// <summary>Comparaison sans casse ni accents : « theorie » trouve « théorie ».</summary>
    private static string Fold(string text)
    {
        string folded = (text ?? "").Trim().ToLowerInvariant()
            .Normalize(NormalizationForm.FormD);
        var clean = new StringBuilder(folded.Length);
        foreach (char letter in folded)
        {
            if (System.Globalization.CharUnicodeInfo.GetUnicodeCategory(letter) !=
                System.Globalization.UnicodeCategory.NonSpacingMark)
            {
                clean.Append(letter);
            }
        }
        return clean.ToString();
    }
}
