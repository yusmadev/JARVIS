using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Jarvis.Core;

namespace Jarvis.Ui;

/// <summary>
/// Le dépôt de cours : ajouter un document, voir ce qui est déjà lu, en
/// retirer un. Le texte reste dans le dossier de données de Jarvis.
/// </summary>
internal sealed class CoursesSection(SettingsPage page, SettingsContext context, CourseNotes? courses = null)
{
    private readonly CourseNotes _courses = courses ?? new CourseNotes();

    public void Bind()
    {
        page.CourseAdd.Click += async (_, _) => await AddAsync();
        page.CourseOpen.Click += (_, _) => OpenFolder();
        Refresh();
    }

    private async Task AddAsync()
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Déposer un cours",
            Filter = "Cours (*.txt;*.md;*.docx;*.pdf;*.png;*.jpg;*.jpeg;*.webp;*.bmp;*.tif;*.tiff)"
                + "|*.txt;*.md;*.docx;*.pdf;*.png;*.jpg;*.jpeg;*.webp;*.bmp;*.tif;*.tiff"
                + "|Tous les fichiers (*.*)|*.*",
            Multiselect = true,
        };
        if (dialog.ShowDialog() != true)
        {
            return;
        }

        await ImportAsync(dialog.FileNames, page.CourseSubject.Text.Trim());
    }

    /// <summary>
    /// Importe une liste de fichiers. Chaque échec devient une ligne du statut :
    /// une image corrompue, un OCR absent ou un disque plein ne font jamais
    /// tomber la fenêtre, et les autres fichiers du lot passent quand même.
    /// </summary>
    internal async Task ImportAsync(IReadOnlyList<string> files, string subject)
    {
        int added = 0;
        var problems = new List<string>();
        foreach (string file in files)
        {
            try
            {
                page.CourseStatus.Text = "Lecture de " + Path.GetFileName(file) + "…";
                await _courses.AddAsync(file, subject);
                added++;
            }
            catch (Exception ex)
            {
                problems.Add(Path.GetFileName(file) + " : " + ex.Message);
            }
        }

        string status = added switch
        {
            0 => "",
            1 => "Cours ajouté : Jarvis peut le citer.",
            _ => $"{added} cours ajoutés : Jarvis peut les citer.",
        };
        if (problems.Count > 0)
        {
            status = (status.Length > 0 ? status + " " : "") + string.Join(" ", problems);
        }
        page.CourseStatus.Text = status;
        Refresh();
    }

    private void Refresh()
    {
        page.CourseList.Children.Clear();
        if (_courses.Documents.Count == 0)
        {
            page.CourseList.Children.Add(new TextBlock
            {
                Text = "Aucun cours déposé pour l'instant.",
                Style = (Style)page.FindResource("Caption"),
            });
            return;
        }

        foreach (CourseDocument document in _courses.Documents.OrderBy(item => item.Label))
        {
            var row = new DockPanel { Margin = new Thickness(0, 6, 0, 0), MaxWidth = 560 };
            var remove = new Button
            {
                Content = "Retirer",
                Style = (Style)page.FindResource("QuietButton"),
                Padding = new Thickness(8, 2, 8, 2),
                HorizontalAlignment = HorizontalAlignment.Right,
            };
            string id = document.Id;
            remove.Click += (_, _) =>
            {
                _courses.Remove(id);
                page.CourseStatus.Text = "Cours retiré.";
                Refresh();
            };
            DockPanel.SetDock(remove, Dock.Right);
            row.Children.Add(remove);
            row.Children.Add(new TextBlock
            {
                Text = document.Label + " — " + document.Characters.ToString("N0") + " caractères",
                TextTrimming = TextTrimming.CharacterEllipsis,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 12, 0),
            });
            page.CourseList.Children.Add(row);
        }
    }

    private void OpenFolder()
    {
        try
        {
            Directory.CreateDirectory(_courses.Root);
            Process.Start(new ProcessStartInfo("explorer.exe", _courses.Root) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            page.CourseStatus.Text = "Dossier indisponible : " + ex.Message;
        }
    }
}
