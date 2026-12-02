namespace Jarvis.Core;

/// <summary>Un défaut trouvé dans un tableau, avec la forme concernée.</summary>
public sealed record BoardIssue(string ShapeId, string Message, bool Blocking)
{
    public override string ToString() =>
        ShapeId.Length == 0 ? Message : $"« {ShapeId} » : {Message}";
}

/// <summary>
/// Le contrôle du tableau avant affichage. Il remplace les heuristiques qui
/// devinaient les carrés et les aires : ce qui ne tient pas debout est signalé,
/// pas corrigé au hasard.
/// </summary>
public static class BoardValidator
{
    public const double CanvasWidth = 1000;

    public const double CanvasHeight = 600;

    private const double Margin = 24;

    /// <summary>Les défauts du document, du plus grave au plus anodin.</summary>
    public static IReadOnlyList<BoardIssue> Validate(BoardDocument document)
    {
        var issues = new List<BoardIssue>();
        var seen = new HashSet<string>(StringComparer.Ordinal);

        foreach (BoardShape shape in document.Shapes)
        {
            if (string.IsNullOrWhiteSpace(shape.Id))
            {
                issues.Add(new BoardIssue("", "forme sans identifiant", true));
            }
            else if (!seen.Add(shape.Id))
            {
                issues.Add(new BoardIssue(shape.Id, "identifiant en double", true));
            }

            BoardBox bounds = shape.Bounds;
            // Un segment vertical n'a pas de largeur : c'est sa longueur qui compte.
            bool degenerate = shape is BoardLine lineShape
                ? Math.Abs(lineShape.From.X - lineShape.To.X) < 0.5 &&
                  Math.Abs(lineShape.From.Y - lineShape.To.Y) < 0.5
                : bounds.Width <= 0 || bounds.Height <= 0;
            if (degenerate)
            {
                issues.Add(new BoardIssue(shape.Id, "taille nulle", true));
            }
            else if (bounds.X < -Margin || bounds.Y < -Margin ||
                     bounds.Right > CanvasWidth + Margin || bounds.Bottom > CanvasHeight + Margin)
            {
                issues.Add(new BoardIssue(shape.Id, "hors de la zone de dessin", false));
            }

            switch (shape)
            {
                case BoardText text when string.IsNullOrWhiteSpace(text.Text):
                    issues.Add(new BoardIssue(shape.Id, "texte vide", true));
                    break;
                case BoardText text when text.Text.Length > 120:
                    issues.Add(new BoardIssue(shape.Id, "texte trop long pour un titre", false));
                    break;
                case BoardNote note when note.Area.Width < 80 || note.Area.Height < 50:
                    issues.Add(new BoardIssue(shape.Id, "post-it trop petit pour son texte", false));
                    break;
                case BoardImage image when string.IsNullOrWhiteSpace(image.Source):
                    issues.Add(new BoardIssue(shape.Id, "image sans adresse", true));
                    break;
                case BoardPlot plot when string.IsNullOrWhiteSpace(plot.Expression):
                    issues.Add(new BoardIssue(shape.Id, "courbe sans expression", true));
                    break;
                case BoardPlot plot when plot.To <= plot.From:
                    issues.Add(new BoardIssue(shape.Id, "intervalle de la courbe inversé", true));
                    break;
                case BoardPolygon polygon when polygon.Points.Count < 3 && !polygon.Style.Filled:
                    issues.Add(new BoardIssue(shape.Id, "polygone à moins de trois points", true));
                    break;
            }
        }

        if (document.Steps.Count == 0)
        {
            issues.Add(new BoardIssue("", "aucune étape : le dessin apparaîtrait d'un bloc", false));
        }

        foreach (BoardStep step in document.Steps)
        {
            foreach (string id in step.Show.Concat(step.Erase).Concat(step.Focus))
            {
                if (!seen.Contains(id))
                {
                    issues.Add(new BoardIssue(id, "étape vers une forme absente", false));
                }
            }
            if (step.Show.Intersect(step.Erase, StringComparer.Ordinal).Any())
            {
                issues.Add(new BoardIssue("", "une étape montre et efface la même forme", false));
            }
        }

        foreach (BoardStroke stroke in document.Ink)
        {
            if (stroke.Points.Count < 2)
            {
                issues.Add(new BoardIssue("", "trait d'encre à moins de deux points", false));
            }
        }

        return issues;
    }

    /// <summary>Vrai si rien n'empêche l'affichage.</summary>
    public static bool IsSound(BoardDocument document) =>
        !Validate(document).Any(issue => issue.Blocking);

    /// <summary>Résumé lisible pour le modèle et le diagnostic.</summary>
    public static string Describe(BoardDocument document)
    {
        IReadOnlyList<BoardIssue> issues = Validate(document);
        if (issues.Count == 0)
        {
            return "Tableau valide.";
        }
        var text = new System.Text.StringBuilder();
        foreach (BoardIssue issue in issues.Take(6))
        {
            text.Append(issue.Blocking ? "• " : "◦ ").Append(issue).Append('\n');
        }
        if (issues.Count > 6)
        {
            text.Append($"… et {issues.Count - 6} autres.\n");
        }
        return text.ToString().TrimEnd('\n');
    }
}
