namespace Jarvis.Core;

/// <summary>
/// La mise en page du tableau : ramener chaque forme dans la zone visible et
/// donner aux post-its une taille minimum. C'est la seule étape qui déplace
/// des formes, et elle est explicite : le reste du code ne devine jamais.
/// </summary>
public static class BoardLayout
{
    public const double CanvasWidth = BoardValidator.CanvasWidth;

    public const double CanvasHeight = BoardValidator.CanvasHeight;

    private const double Margin = 28;

    private const double NoteMinWidth = 150;

    private const double NoteMinHeight = 70;

    /// <summary>Une copie du document dont toutes les formes tiennent dans la zone.</summary>
    public static BoardDocument Normalize(BoardDocument document)
    {
        var shapes = new List<BoardShape>(document.Shapes.Count);
        foreach (BoardShape shape in document.Shapes)
        {
            shapes.Add(Fit(shape));
        }

        return new BoardDocument
        {
            Version = document.Version,
            Title = document.Title,
            Subject = document.Subject,
            Shapes = shapes,
            Steps = document.Steps,
            Ink = document.Ink,
            Updated = document.Updated,
        };
    }

    /// <summary>Une forme ramenée dans la zone, agrandie si c'est un post-it illisible.</summary>
    public static BoardShape Fit(BoardShape shape)
    {
        shape = Grow(shape);
        BoardBox bounds = shape.Bounds;
        double dx = 0;
        double dy = 0;

        if (bounds.Right > CanvasWidth - Margin)
        {
            dx = CanvasWidth - Margin - bounds.Right;
        }
        if (bounds.X + dx < Margin)
        {
            dx = Margin - bounds.X;
        }
        if (bounds.Bottom > CanvasHeight - Margin)
        {
            dy = CanvasHeight - Margin - bounds.Bottom;
        }
        if (bounds.Y + dy < Margin)
        {
            dy = Margin - bounds.Y;
        }

        return Math.Abs(dx) < 0.5 && Math.Abs(dy) < 0.5 ? shape : shape.Moved(dx, dy);
    }

    /// <summary>Donne une taille lisible aux formes qui portent du texte.</summary>
    private static BoardShape Grow(BoardShape shape)
    {
        switch (shape)
        {
            case BoardNote note when note.Area.Width < NoteMinWidth || note.Area.Height < NoteMinHeight:
                return note with
                {
                    Area = new BoardBox(note.Area.X, note.Area.Y,
                        Math.Max(note.Area.Width, NoteMinWidth),
                        Math.Max(note.Area.Height, NoteMinHeight)),
                };
            case BoardText text when text.Size < 12:
                return text with { Size = 12 };
            case BoardPlot plot when plot.Area.Width < 160 || plot.Area.Height < 120:
                return plot with
                {
                    Area = new BoardBox(plot.Area.X, plot.Area.Y,
                        Math.Max(plot.Area.Width, 160),
                        Math.Max(plot.Area.Height, 120)),
                };
        }
        return shape;
    }

}
