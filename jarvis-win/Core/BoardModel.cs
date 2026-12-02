namespace Jarvis.Core;

/// <summary>
/// Un point du tableau, dans la zone de dessin 1000 × 600 : x vers la droite,
/// y vers le bas. Le rendu met cette zone à l'échelle de la fenêtre.
/// </summary>
public readonly record struct BoardPoint(double X, double Y);

/// <summary>Un rectangle de la zone de dessin, coin haut-gauche puis taille.</summary>
public readonly record struct BoardBox(double X, double Y, double Width, double Height)
{
    public double Right => X + Width;

    public double Bottom => Y + Height;

    public double CenterX => X + Width / 2;

    public double CenterY => Y + Height / 2;

    public bool Contains(BoardPoint point) =>
        point.X >= X && point.X <= Right && point.Y >= Y && point.Y <= Bottom;

    /// <summary>Élargit la boîte de tous les côtés : sert aux zones de clic.</summary>
    public BoardBox Grow(double margin) =>
        new(X - margin, Y - margin, Width + 2 * margin, Height + 2 * margin);

    public static BoardBox Around(IEnumerable<BoardPoint> points)
    {
        double minX = double.MaxValue, minY = double.MaxValue;
        double maxX = double.MinValue, maxY = double.MinValue;
        bool any = false;
        foreach (BoardPoint point in points)
        {
            any = true;
            minX = Math.Min(minX, point.X);
            minY = Math.Min(minY, point.Y);
            maxX = Math.Max(maxX, point.X);
            maxY = Math.Max(maxY, point.Y);
        }
        return any ? new BoardBox(minX, minY, maxX - minX, maxY - minY) : new BoardBox(0, 0, 0, 0);
    }
}

/// <summary>L'apparence d'une forme, séparée de sa géométrie.</summary>
public sealed record BoardStyle(
    string Color = "encre",
    double Width = 2.6,
    bool Dashed = false,
    bool Filled = false);

/// <summary>
/// Une forme du tableau. Chaque type porte ses propres données : plus de
/// vingt propriétés plates dont la moitié ne servent qu'à un seul type.
/// </summary>
public abstract record BoardShape
{
    public string Id { get; init; } = "";

    public BoardStyle Style { get; init; } = new();

    /// <summary>Le nom du type dans le JSON, en français, comme le schéma de l'outil.</summary>
    public abstract string Kind { get; }

    /// <summary>La zone occupée, pour le clic, le cadrage et les collisions.</summary>
    public abstract BoardBox Bounds { get; }

    /// <summary>Une copie déplacée : l'édition ne modifie jamais la forme d'origine.</summary>
    public abstract BoardShape Moved(double dx, double dy);
}

public sealed record BoardDot : BoardShape
{
    public BoardPoint At { get; init; }

    public override string Kind => "point";

    public override BoardBox Bounds => new(At.X - 5, At.Y - 5, 10, 10);

    public override BoardShape Moved(double dx, double dy) =>
        this with { At = new BoardPoint(At.X + dx, At.Y + dy) };
}

public sealed record BoardLine : BoardShape
{
    public BoardPoint From { get; init; }

    public BoardPoint To { get; init; }

    /// <summary>Pointe de flèche au bout.</summary>
    public bool Arrow { get; init; }

    /// <summary>Droite entière au lieu d'un segment : prolongée sur la zone.</summary>
    public bool Infinite { get; init; }

    public override string Kind => Infinite ? "droite" : Arrow ? "fleche" : "segment";

    public override BoardBox Bounds => BoardBox.Around([From, To]);

    public override BoardShape Moved(double dx, double dy) => this with
    {
        From = new BoardPoint(From.X + dx, From.Y + dy),
        To = new BoardPoint(To.X + dx, To.Y + dy),
    };
}

public sealed record BoardCircle : BoardShape
{
    public BoardPoint Center { get; init; }

    public double Radius { get; init; } = 60;

    public override string Kind => "cercle";

    public override BoardBox Bounds =>
        new(Center.X - Radius, Center.Y - Radius, Radius * 2, Radius * 2);

    public override BoardShape Moved(double dx, double dy) =>
        this with { Center = new BoardPoint(Center.X + dx, Center.Y + dy) };
}

/// <summary>Rectangle, carré ou zone remplie : la même géométrie, un libellé en plus.</summary>
public sealed record BoardRect : BoardShape
{
    public BoardBox Area { get; init; }

    public double Radius { get; init; }

    /// <summary>Libellé centré, par exemple « a² » sur le carré d'un côté.</summary>
    public string Label { get; init; } = "";

    public override string Kind => "rectangle";

    public override BoardBox Bounds => Area;

    public override BoardShape Moved(double dx, double dy) =>
        this with { Area = new BoardBox(Area.X + dx, Area.Y + dy, Area.Width, Area.Height) };
}

public sealed record BoardPolygon : BoardShape
{
    public IReadOnlyList<BoardPoint> Points { get; init; } = [];

    public string Label { get; init; } = "";

    public override string Kind => Style.Filled ? "aire" : "polygone";

    public override BoardBox Bounds => BoardBox.Around(Points);

    public override BoardShape Moved(double dx, double dy) => this with
    {
        Points = Points.Select(point => new BoardPoint(point.X + dx, point.Y + dy)).ToList(),
    };
}

public sealed record BoardText : BoardShape
{
    public BoardPoint At { get; init; }

    public string Text { get; init; } = "";

    /// <summary>Taille de la police en pixels de la zone de dessin.</summary>
    public double Size { get; init; } = 22;

    public string Align { get; init; } = "gauche";

    public override string Kind => "texte";

    /// <summary>Estimation : le rendu affine avec la vraie mesure du texte.</summary>
    public override BoardBox Bounds =>
        new(At.X, At.Y - Size, Math.Max(20, Text.Length * Size * 0.52), Size * 1.35);

    public override BoardShape Moved(double dx, double dy) =>
        this with { At = new BoardPoint(At.X + dx, At.Y + dy) };
}

public sealed record BoardNote : BoardShape
{
    public BoardBox Area { get; init; }

    public string Text { get; init; } = "";

    public override string Kind => "note";

    public override BoardBox Bounds => Area;

    public override BoardShape Moved(double dx, double dy) =>
        this with { Area = new BoardBox(Area.X + dx, Area.Y + dy, Area.Width, Area.Height) };
}

public sealed record BoardImage : BoardShape
{
    public BoardBox Area { get; init; }

    public string Source { get; init; } = "";

    public string Credit { get; init; } = "";

    public override string Kind => "image";

    public override BoardBox Bounds => Area;

    public override BoardShape Moved(double dx, double dy) =>
        this with { Area = new BoardBox(Area.X + dx, Area.Y + dy, Area.Width, Area.Height) };
}

/// <summary>Une courbe de fonction, tracée dans une zone.</summary>
public sealed record BoardPlot : BoardShape
{
    public BoardBox Area { get; init; }

    public string Expression { get; init; } = "";

    public double From { get; init; } = -5;

    public double To { get; init; } = 5;

    public override string Kind => "courbe";

    public override BoardBox Bounds => Area;

    public override BoardShape Moved(double dx, double dy) =>
        this with { Area = new BoardBox(Area.X + dx, Area.Y + dy, Area.Width, Area.Height) };
}

/// <summary>Un angle marqué en son sommet, entre deux rayons.</summary>
public sealed record BoardAngle : BoardShape
{
    public BoardPoint Vertex { get; init; }

    public BoardPoint ArmA { get; init; }

    public BoardPoint ArmB { get; init; }

    public override string Kind => "angle";

    public override BoardBox Bounds => BoardBox.Around([Vertex, ArmA, ArmB]);

    public override BoardShape Moved(double dx, double dy) => this with
    {
        Vertex = new BoardPoint(Vertex.X + dx, Vertex.Y + dy),
        ArmA = new BoardPoint(ArmA.X + dx, ArmA.Y + dy),
        ArmB = new BoardPoint(ArmB.X + dx, ArmB.Y + dy),
    };
}

/// <summary>
/// Une étape de l'explication : une phrase dite, et ce qui apparaît, s'efface
/// ou est mis en avant à ce moment-là. C'est l'unité qui synchronise la voix
/// et le dessin.
/// </summary>
public sealed record BoardStep(
    string Say,
    IReadOnlyList<string> Show,
    IReadOnlyList<string> Erase,
    IReadOnlyList<string> Focus);

/// <summary>Un trait libre de l'élève, dans son propre calque.</summary>
public sealed record BoardStroke(
    IReadOnlyList<BoardPoint> Points,
    string Color,
    double Width,
    bool Highlight);

/// <summary>
/// Le tableau lui-même : un document, pas un effet d'affichage. Il se sauvegarde,
/// se partage et se rouvre sans dépendre de la fenêtre.
/// </summary>
public sealed class BoardDocument
{
    public int Version { get; init; } = 1;

    public string Title { get; init; } = "Tableau";

    public string Subject { get; init; } = "";

    public List<BoardShape> Shapes { get; init; } = [];

    public List<BoardStep> Steps { get; init; } = [];

    public List<BoardStroke> Ink { get; init; } = [];

    public DateTimeOffset Updated { get; init; } = DateTimeOffset.Now;

    public static BoardDocument Empty { get; } = new();

    /// <summary>Une copie avec une forme remplacée, une ajoutée ou retirée.</summary>
    public BoardDocument Replace(BoardShape shape) => new()
    {
        Version = Version,
        Title = Title,
        Subject = Subject,
        Shapes = Shapes.Select(item => item.Id == shape.Id ? shape : item).ToList(),
        Steps = Steps,
        Ink = Ink,
        Updated = DateTimeOffset.Now,
    };

    public BoardDocument Add(BoardShape shape) => new()
    {
        Version = Version,
        Title = Title,
        Subject = Subject,
        Shapes = [.. Shapes, shape],
        Steps = Steps,
        Ink = Ink,
        Updated = DateTimeOffset.Now,
    };

    public BoardDocument Remove(string id) => new()
    {
        Version = Version,
        Title = Title,
        Subject = Subject,
        Shapes = Shapes.Where(shape => shape.Id != id).ToList(),
        Steps = Steps,
        Ink = Ink,
        Updated = DateTimeOffset.Now,
    };

    public BoardDocument WithInk(IReadOnlyList<BoardStroke> ink) => new()
    {
        Version = Version,
        Title = Title,
        Subject = Subject,
        Shapes = Shapes,
        Steps = Steps,
        Ink = ink.ToList(),
        Updated = DateTimeOffset.Now,
    };

    public BoardShape? Find(string id) => Shapes.FirstOrDefault(shape => shape.Id == id);
}

/// <summary>
/// Le tableau, dans l'interface. Un outil du modèle le remplit : la couche Core
/// ne connaît pas la fenêtre, elle passe par ce point d'entrée.
/// </summary>
public static class Board
{
    /// <summary>Ouvre (ou met à jour) le tableau et renvoie un texte court pour le modèle.</summary>
    public static Func<BoardDocument, string>? Show { get; set; }
}
