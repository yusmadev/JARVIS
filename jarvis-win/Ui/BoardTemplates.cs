using Jarvis.Core;

namespace Jarvis.Ui;

/// <summary>Trois points de départ réutilisables, dans l'esprit d'un tableau Canva.</summary>
public static class BoardTemplates
{
    public static BoardScene Frise(string title)
    {
        var elements = new List<BoardElement>
        {
            new() { Id = "ligne", Kind = "fleche", X1 = 100, Y1 = 300, X2 = 900, Y2 = 300, Color = "gris", Width = 2 },
            new() { Id = "date1", Kind = "point", X1 = 220, Y1 = 300, Color = "bleu" },
            new() { Id = "date2", Kind = "point", X1 = 500, Y1 = 300, Color = "bleu" },
            new() { Id = "date3", Kind = "point", X1 = 780, Y1 = 300, Color = "bleu" },
            new() { Id = "t1", Kind = "texte", X1 = 190, Y1 = 255, Text = "1789", Width = 26, Color = "encre" },
            new() { Id = "t2", Kind = "texte", X1 = 470, Y1 = 255, Text = "1792", Width = 26, Color = "encre" },
            new() { Id = "t3", Kind = "texte", X1 = 750, Y1 = 255, Text = "1799", Width = 26, Color = "encre" },
            new() { Id = "n1", Kind = "note", X1 = 120, Y1 = 350, X2 = 330, Y2 = 470, Text = "Révolution française", Color = "orange" },
            new() { Id = "n2", Kind = "note", X1 = 390, Y1 = 350, X2 = 610, Y2 = 470, Text = "Proclamation de la République", Color = "vert" },
            new() { Id = "n3", Kind = "note", X1 = 670, Y1 = 350, X2 = 890, Y2 = 470, Text = "Coup d'État de Bonaparte", Color = "violet" },
        };
        var steps = new List<BoardStep>
        {
            new("Je trace la frise.", ["ligne"], [], ["ligne"]),
            new("1789.", ["date1", "t1"], [], ["date1"]),
            new("1792.", ["date2", "t2"], [], ["date2"]),
            new("1799.", ["date3", "t3"], [], ["date3"]),
            new("Les trois repères.", ["n1", "n2", "n3"], [], ["n1"]),
        };
        return new BoardScene(title, elements, steps);
    }

    public static BoardScene CarteMentale(string title)
    {
        var elements = new List<BoardElement>
        {
            new() { Id = "centre", Kind = "note", X1 = 400, Y1 = 250, X2 = 600, Y2 = 340, Text = "Idée centrale", Color = "bleu" },
            new() { Id = "b1", Kind = "segment", X1 = 400, Y1 = 295, X2 = 230, Y2 = 170, Color = "gris" },
            new() { Id = "b2", Kind = "segment", X1 = 600, Y1 = 295, X2 = 770, Y2 = 170, Color = "gris" },
            new() { Id = "b3", Kind = "segment", X1 = 500, Y1 = 340, X2 = 500, Y2 = 480, Color = "gris" },
            new() { Id = "n1", Kind = "note", X1 = 70, Y1 = 90, X2 = 260, Y2 = 190, Text = "Branche 1", Color = "orange" },
            new() { Id = "n2", Kind = "note", X1 = 740, Y1 = 90, X2 = 930, Y2 = 190, Text = "Branche 2", Color = "vert" },
            new() { Id = "n3", Kind = "note", X1 = 380, Y1 = 480, X2 = 620, Y2 = 580, Text = "Branche 3", Color = "violet" },
        };
        var steps = new List<BoardStep>
        {
            new("L'idée centrale.", ["centre"], [], ["centre"]),
            new("Une première branche.", ["b1", "n1"], [], ["n1"]),
            new("Une deuxième branche.", ["b2", "n2"], [], ["n2"]),
            new("Une troisième branche.", ["b3", "n3"], [], ["n3"]),
        };
        return new BoardScene(title, elements, steps);
    }

    public static BoardScene Organigramme(string title)
    {
        var elements = new List<BoardElement>
        {
            new() { Id = "haut", Kind = "rectangle", X1 = 380, Y1 = 80, X2 = 620, Y2 = 160, Color = "bleu" },
            new() { Id = "haut_t", Kind = "texte", X1 = 420, Y1 = 105, Text = "Départ", Width = 24 },
            new() { Id = "lien1", Kind = "fleche", X1 = 500, Y1 = 160, X2 = 260, Y2 = 260, Color = "gris" },
            new() { Id = "lien2", Kind = "fleche", X1 = 500, Y1 = 160, X2 = 740, Y2 = 260, Color = "gris" },
            new() { Id = "g1", Kind = "rectangle", X1 = 100, Y1 = 260, X2 = 380, Y2 = 350, Color = "vert" },
            new() { Id = "g1_t", Kind = "texte", X1 = 150, Y1 = 290, Text = "Étape A", Width = 24 },
            new() { Id = "g2", Kind = "rectangle", X1 = 620, Y1 = 260, X2 = 900, Y2 = 350, Color = "orange" },
            new() { Id = "g2_t", Kind = "texte", X1 = 670, Y1 = 290, Text = "Étape B", Width = 24 },
        };
        var steps = new List<BoardStep>
        {
            new("On part d'ici.", ["haut", "haut_t"], [], ["haut"]),
            new("Deux chemins possibles.", ["lien1", "lien2"], [], ["lien1"]),
            new("Première étape.", ["g1", "g1_t"], [], ["g1"]),
            new("Deuxième étape.", ["g2", "g2_t"], [], ["g2"]),
        };
        return new BoardScene(title, elements, steps);
    }
}
