using System.IO;
using System.IO.Compression;
using Jarvis.Core;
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
        string file = Write("scan.pdf", "%PDF-1.4");

        InvalidOperationException error = Assert.Throws<InvalidOperationException>(() => notes.Add(file));

        Assert.Contains(".docx", error.Message);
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
