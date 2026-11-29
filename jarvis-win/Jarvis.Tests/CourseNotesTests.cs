using System.IO;
using System.IO.Compression;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Controls;
using Jarvis.Core;
using Jarvis.Ui;
using Xunit;

namespace Jarvis.Tests;

/// <summary>
/// Le dépôt de cours : import d'un fichier, extraction du texte, recherche
/// par passage, retrait. Tout se passe dans un dossier temporaire.
/// </summary>
public sealed class CourseNotesTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "jarvis-cours-" + Guid.NewGuid().ToString("N"));

    private readonly string _sources = Path.Combine(Path.GetTempPath(), "jarvis-sources-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        foreach (string folder in new[] { _root, _sources })
        {
            try
            {
                Directory.Delete(folder, recursive: true);
            }
            catch (IOException)
            {
            }
        }
    }

    [Fact]
    public void Markdown_deposit_is_searchable_with_its_course_name()
    {
        var notes = new CourseNotes(_root);
        string file = Write("photosynthese.md", "# Photosynthèse\n\nLes chloroplastes captent la lumière.");

        CourseDocument document = notes.Add(file, "SVT");

        Assert.Equal("SVT — photosynthese.md", document.Label);
        Assert.Single(notes.Documents);

        string found = notes.Search("chloroplastes");

        Assert.Contains("photosynthese.md", found);
        Assert.Contains("chloroplastes", found, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Word_document_text_is_extracted()
    {
        var notes = new CourseNotes(_root);
        string file = WriteDocx("pythagore.docx", "Théorème de Pythagore : le carré de l'hypoténuse.");

        notes.Add(file, "Maths");

        string found = notes.Search("hypotenuse");

        Assert.Contains("Pythagore", found);
        Assert.DoesNotContain("<w:", found);
    }

    [Fact]
    public void Unsupported_format_is_refused_with_a_useful_message()
    {
        var notes = new CourseNotes(_root);
        string file = Write("classeur.xlsx", "contenu");

        InvalidOperationException error = Assert.Throws<InvalidOperationException>(() => notes.Add(file));

        Assert.Contains(".pdf", error.Message);
        Assert.Empty(notes.Documents);
        Assert.Empty(Directory.Exists(_root) ? Directory.GetDirectories(_root) : []);
    }

    [Fact]
    public void Search_can_be_limited_to_one_course()
    {
        var notes = new CourseNotes(_root);
        notes.Add(Write("svt.md", "Les chloroplastes captent la lumière."), "SVT");
        notes.Add(Write("histoire.md", "Les chloroplastes n'existaient pas en 1789."), "Histoire");

        string found = notes.Search("chloroplastes", "SVT");

        Assert.Contains("SVT", found);
        Assert.DoesNotContain("Histoire", found);
    }

    [Fact]
    public void Search_without_match_says_so()
    {
        var notes = new CourseNotes(_root);
        notes.Add(Write("cours.md", "Une phrase sans le mot cherché."), "Français");

        string found = notes.Search("trigonometrie");

        Assert.Contains("Aucun passage", found);
    }

    [Fact]
    public void Remove_deletes_the_files_and_the_index_entry()
    {
        var notes = new CourseNotes(_root);
        CourseDocument document = notes.Add(Write("cours.md", "Du texte à réviser."), "SVT");

        notes.Remove(document.Id);

        Assert.Empty(notes.Documents);
        Assert.False(Directory.Exists(Path.Combine(_root, document.Id)));
        Assert.Empty(new CourseNotes(_root).Documents);
    }

    [Fact]
    public void La_citation_dun_PDF_donne_le_numero_de_page()
    {
        var notes = new CourseNotes(_root);
        string file = WritePdfPages("chapitre.pdf",
            "La photosynthese capte la lumiere",
            "Le theoreme de Pythagore relie les cotes");

        notes.Add(file, "SVT");

        string first = notes.Search("lumiere");
        string second = notes.Search("Pythagore");
        Assert.Contains("chapitre.pdf (page 1)", first);
        Assert.Contains("chapitre.pdf (page 2)", second);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Le_texte_dun_PDF_est_extrait_et_cite(bool compress)
    {
        var notes = new CourseNotes(_root);
        string file = WritePdf("photosynthese.pdf", "La photosynthese capte la lumiere du soleil", compress);

        CourseDocument document = notes.Add(file, "SVT");

        Assert.Equal("SVT — photosynthese.pdf", document.Label);
        string found = notes.Search("lumiere");
        Assert.Contains("photosynthese.pdf", found);
        Assert.Contains("lumiere", found, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Un_PDF_sans_texte_renvoie_vers_la_photo()
    {
        var notes = new CourseNotes(_root);
        string file = WritePdf("scan.pdf", "q 100 0 0 100 0 0 cm /Im1 Do Q", compress: false,
            textOperators: false);

        InvalidOperationException error = Assert.Throws<InvalidOperationException>(() => notes.Add(file));

        Assert.Contains("photo", error.Message);
        Assert.Empty(notes.Documents);
    }

    [Fact]
    public async Task Une_photo_est_lue_par_lOCR_et_citee()
    {
        var notes = new CourseNotes(_root,
            new FakeOcr("La photosynthese capte la lumiere du soleil."));
        string photo = Write("page-12.jpg", "octets d'une photo");

        CourseDocument document = await notes.AddAsync(photo, "SVT");

        Assert.Equal("SVT — page-12.jpg", document.Label);
        Assert.True(File.Exists(Path.Combine(_root, document.Id, "document.jpg")));
        string found = notes.Search("lumiere");
        Assert.Contains("page-12.jpg", found);
        Assert.Contains("photosynthese", found, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Une_photo_sans_texte_reconnu_le_dit()
    {
        var notes = new CourseNotes(_root, new FakeOcr(""));

        InvalidOperationException error = await Assert.ThrowsAsync<InvalidOperationException>(
            () => notes.AddAsync(Write("floue.jpg", "octets")));

        Assert.Contains("Aucun texte reconnu", error.Message);
        Assert.Empty(notes.Documents);
    }

    [Fact]
    public void Lerreur_dimport_saffiche_dans_les_reglages()
    {
        WpfHost.Run(() =>
        {
            using var probe = new SettingsProbe();
            SettingsPage page = probe.NewPage();
            var notes = new CourseNotes(
                Path.Combine(TestData.Folder, "cours-" + Guid.NewGuid().ToString("N")[..8]),
                new BrokenOcr());
            var section = new CoursesSection(page, page.Context, notes);
            string corrupted = Path.Combine(TestData.Folder, "corrompue.jpg");
            Directory.CreateDirectory(TestData.Folder);
            File.WriteAllText(corrupted, "ceci n'est pas une image");

            // Comme un clic sur « Ajouter un cours » : l'erreur doit finir dans le statut.
            section.ImportAsync([corrupted], "SVT").GetAwaiter().GetResult();

            string status = SettingsProbe.Find<TextBlock>(page, "CourseStatus").Text;
            Assert.Contains("corrompue.jpg", status);
            Assert.Contains("Image illisible", status);
            Assert.Empty(notes.Documents);
        });
    }

    [Fact]
    public void Le_modele_voit_loutil_de_recherche_dans_les_cours()
    {
        using var document = System.Text.Json.JsonDocument.Parse(ToolBox.Schema);

        Assert.Contains(document.RootElement.EnumerateArray(), item =>
            item.GetProperty("function").GetProperty("name").GetString() == "cours_cherche");
    }

    private string Write(string name, string text)
    {
        Directory.CreateDirectory(_sources);
        string path = Path.Combine(_sources, name);
        File.WriteAllText(path, text);
        return path;
    }

    /// <summary>Un PDF minimal : un flux de contenu, compressé ou non.</summary>
    private string WritePdf(string name, string content, bool compress, bool textOperators = true)
    {
        byte[] text = Encoding.Latin1.GetBytes(textOperators
            ? "BT /F1 12 Tf 72 720 Td (" + content + ") Tj ET"
            : content);
        byte[] payload = compress ? Zlib(text) : text;
        using var pdf = new MemoryStream();
        void Write(string part) => pdf.Write(Encoding.Latin1.GetBytes(part));
        Write("%PDF-1.4\n1 0 obj << /Type /Catalog >> endobj\n");
        Write($"4 0 obj << /Length {payload.Length} >>\nstream\n");
        pdf.Write(payload);
        Write("\nendstream\nendobj\ntrailer << /Root 1 0 R >>\n%%EOF\n");
        Directory.CreateDirectory(_sources);
        string path = Path.Combine(_sources, name);
        File.WriteAllBytes(path, pdf.ToArray());
        return path;
    }

    /// <summary>Un PDF de plusieurs pages : un flux de contenu par page.</summary>
    private string WritePdfPages(string name, params string[] pages)
    {
        using var pdf = new MemoryStream();
        void Write(string part) => pdf.Write(Encoding.Latin1.GetBytes(part));
        Write("%PDF-1.4\n1 0 obj << /Type /Catalog >> endobj\n");
        for (int index = 0; index < pages.Length; index++)
        {
            byte[] content = Encoding.Latin1.GetBytes(
                "BT /F1 12 Tf 72 720 Td (" + pages[index] + ") Tj ET");
            byte[] payload = Zlib(content);
            Write($"{4 + index} 0 obj << /Length {payload.Length} >>\nstream\n");
            pdf.Write(payload);
            Write("\nendstream\nendobj\n");
        }
        Write("trailer << /Root 1 0 R >>\n%%EOF\n");
        Directory.CreateDirectory(_sources);
        string path = Path.Combine(_sources, name);
        File.WriteAllBytes(path, pdf.ToArray());
        return path;
    }

    private static byte[] Zlib(byte[] data)
    {
        using var output = new MemoryStream();
        using (var zlib = new ZLibStream(output, CompressionLevel.Optimal, leaveOpen: true))
        {
            zlib.Write(data);
        }
        return output.ToArray();
    }

    [Fact]
    public async Task Un_OCR_en_panne_donne_une_erreur_et_najoute_rien()
    {
        var notes = new CourseNotes(_root, new BrokenOcr());

        InvalidOperationException error = await Assert.ThrowsAsync<InvalidOperationException>(
            () => notes.AddAsync(Write("corrompue.jpg", "octets")));

        Assert.Contains("Image illisible", error.Message);
        Assert.Empty(notes.Documents);
        Assert.Empty(Directory.Exists(_root) ? Directory.GetDirectories(_root) : []);
    }

    [Fact]
    public async Task Une_image_corrompue_reste_une_erreur_lisible_avec_lOCR_windows()
    {
        bool available;
        try
        {
            available = WindowsCourseOcr.Available;
        }
        catch (Exception)
        {
            available = false;
        }
        if (!available)
        {
            // Aucun module OCR installé : le cas est couvert par les faux OCR.
            return;
        }

        string photo = Write("vraiment-corrompue.jpg", "ceci n'est pas une image");
        var notes = new CourseNotes(_root, new WindowsCourseOcr());

        InvalidOperationException error = await Assert.ThrowsAsync<InvalidOperationException>(
            () => notes.AddAsync(photo));

        Assert.Contains("Image illisible", error.Message);
        Assert.Empty(notes.Documents);
    }

    /// <summary>Un OCR factice : les tests n'ont pas besoin d'yeux ni de langue installée.</summary>
    private sealed class FakeOcr(string text) : ICourseOcr
    {
        public Task<string> ReadAsync(string path, CancellationToken token = default) =>
            Task.FromResult(text);
    }

    /// <summary>Un OCR qui échoue comme le décodeur WinRT : exception système.</summary>
    private sealed class BrokenOcr : ICourseOcr
    {
        public Task<string> ReadAsync(string path, CancellationToken token = default) =>
            Task.FromException<string>(
                new System.Runtime.InteropServices.COMException("décodage impossible"));
    }

    private string WriteDocx(string name, string body)
    {
        Directory.CreateDirectory(_sources);
        string path = Path.Combine(_sources, name);
        using ZipArchive archive = ZipFile.Open(path, ZipArchiveMode.Create);
        ZipArchiveEntry entry = archive.CreateEntry("word/document.xml");
        using var writer = new StreamWriter(entry.Open());
        writer.Write("<?xml version=\"1.0\" encoding=\"utf-8\"?>" +
                     "<w:document xmlns:w=\"http://schemas.openxmlformats.org/wordprocessingml/2006/main\">" +
                     "<w:body><w:p><w:r><w:t>" + body + "</w:t></w:r></w:p></w:body></w:document>");
        return path;
    }
}
