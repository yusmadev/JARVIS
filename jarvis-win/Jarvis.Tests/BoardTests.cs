using System.IO;
using System.Text.Json;
using Jarvis.Core;
using Xunit;

namespace Jarvis.Tests;

/// <summary>
/// Le cœur du tableau : le format fait l'aller-retour sans rien perdre, le
/// validateur dit ce qui cloche, la mise en page ramène tout dans la zone, et
/// un carré est bien construit sur son côté.
/// </summary>
public class BoardTests
{
    [Fact]
    public void LeFichierBoardFaitUnAllerRetourSansPerte()
    {
        var document = new BoardDocument
        {
            Title = "Pythagore",
            Shapes =
            [
                new BoardDot { Id = "a", At = new BoardPoint(10, 20) },
                new BoardLine { Id = "bc", From = new BoardPoint(1, 2), To = new BoardPoint(3, 4), Arrow = true },
                new BoardCircle { Id = "c", Center = new BoardPoint(100, 100), Radius = 40, Style = new BoardStyle("bleu", 3, true, true) },
                new BoardRect { Id = "r", Area = new BoardBox(10, 10, 80, 40), Label = "a^2" },
                new BoardPolygon
                {
                    Id = "p",
                    Points = [new BoardPoint(0, 0), new BoardPoint(10, 0), new BoardPoint(5, 9)],
                    Label = "aire",
                    Style = new BoardStyle("vert", 2, false, true),
                },
                new BoardText { Id = "t", At = new BoardPoint(50, 60), Text = "Thalès", Size = 28 },
                new BoardNote { Id = "n", Area = new BoardBox(200, 200, 160, 80), Text = "idée" },
                new BoardPlot { Id = "f", Area = new BoardBox(400, 100, 240, 160), Expression = "x^2 - 3", From = -4, To = 4 },
                new BoardAngle { Id = "ang", Vertex = new BoardPoint(100, 300), ArmA = new BoardPoint(200, 300), ArmB = new BoardPoint(100, 400) },
                new BoardImage { Id = "img", Area = new BoardBox(600, 300, 120, 90), Source = "photo.png", Credit = "moi" },
            ],
            Steps =
            [
                new BoardStep("On commence.", ["a", "bc"], [], ["a"]),
                new BoardStep("Puis le cercle.", ["c"], ["bc"], []),
            ],
            Ink = [new BoardStroke([new BoardPoint(1, 1), new BoardPoint(2, 2)], "orange", 4, true)],
        };

        string json = BoardJson.Write(document);
        BoardDocument? read = BoardJson.Read(json);

        Assert.NotNull(read);
        Assert.Equal(document.Title, read!.Title);
        Assert.Equal(document.Shapes.Count, read.Shapes.Count);
        Assert.Equal(document.Shapes.Select(shape => shape.Id), read.Shapes.Select(shape => shape.Id));
        Assert.Equal(document.Shapes.Select(shape => shape.Kind), read.Shapes.Select(shape => shape.Kind));
        Assert.Equal(2, read.Steps.Count);
        Assert.Equal(["a", "bc"], read.Steps[0].Show);
        Assert.Equal(["bc"], read.Steps[1].Erase);
        Assert.True(read.Ink[0].Highlight);
        Assert.Equal(2, read.Ink[0].Points.Count);
        Assert.Single(read.Shapes.OfType<BoardPlot>());
    }

    [Fact]
    public void LeValidateurSignaleLesDefautsBloquants()
    {
        var document = new BoardDocument
        {
            Shapes =
            [
                new BoardDot { Id = "a", At = new BoardPoint(10, 10) },
                new BoardDot { Id = "a", At = new BoardPoint(20, 20) },
                new BoardText { Id = "vide", At = new BoardPoint(30, 30), Text = "" },
            ],
            Steps = [new BoardStep("", ["a", "fantome"], [], [])],
        };

        IReadOnlyList<BoardIssue> issues = BoardValidator.Validate(document);

        Assert.Contains(issues, issue => issue.Message.Contains("double") && issue.Blocking);
        Assert.Contains(issues, issue => issue.Message.Contains("texte vide") && issue.Blocking);
        Assert.Contains(issues, issue => issue.ShapeId == "fantome" && !issue.Blocking);
    }

    [Fact]
    public void UnCarreEstColleAuCoteEtTourneVersLExterieur()
    {
        // Triangle A(100,150), B(400,150), C(500,120) : le carré sur AB doit
        // descendre, du côté opposé au sommet C, et tenir dans la zone.
        string json = """
        {
          "titre": "Pythagore",
          "elements": [
            { "id": "a", "type": "point", "x1": 100, "y1": 150 },
            { "id": "b", "type": "point", "x1": 400, "y1": 150 },
            { "id": "c", "type": "point", "x1": 500, "y1": 120 },
            { "id": "carre_ab", "type": "carre", "x1": 100, "y1": 150, "x2": 400, "y2": 150, "x3": 500, "y3": 120 }
          ],
          "etapes": [ { "dit": "Voilà.", "montre": ["carre_ab"] } ]
        }
        """;

        (BoardDocument? document, string? error) = BoardBuilder.Build(
            JsonDocument.Parse(json).RootElement);

        Assert.Null(error);
        BoardPolygon square = Assert.IsType<BoardPolygon>(Assert.Single(document!.Shapes.OfType<BoardPolygon>()));
        Assert.Equal(4, square.Points.Count);
        Assert.Equal(100, square.Points[0].X, 3);
        Assert.Equal(150, square.Points[0].Y, 3);
        Assert.Equal(400, square.Points[1].X, 3);
        Assert.Equal(150, square.Points[1].Y, 3);
        // Le carré descend : ses deux derniers sommets sont sous le segment AB.
        Assert.Equal(450, square.Points[2].Y, 3);
        Assert.Equal(450, square.Points[3].Y, 3);
        Assert.Equal("a^2", square.Label);
    }

    [Fact]
    public void LaMiseEnPageRameneToutDansLaZone()
    {
        var document = new BoardDocument
        {
            Shapes =
            [
                new BoardDot { Id = "coin", At = new BoardPoint(1500, -200) },
                new BoardNote { Id = "petit", Area = new BoardBox(0, 0, 20, 10), Text = "trop petit" },
            ],
            Steps = [new BoardStep("", ["coin", "petit"], [], [])],
        };

        BoardDocument fitted = BoardLayout.Normalize(document);

        foreach (BoardShape shape in fitted.Shapes)
        {
            Assert.InRange(shape.Bounds.X, 0, BoardValidator.CanvasWidth);
            Assert.InRange(shape.Bounds.Right, 0, BoardValidator.CanvasWidth);
            Assert.InRange(shape.Bounds.Y, 0, BoardValidator.CanvasHeight);
            Assert.InRange(shape.Bounds.Bottom, 0, BoardValidator.CanvasHeight);
        }
        BoardNote note = Assert.IsType<BoardNote>(fitted.Find("petit"));
        Assert.True(note.Area.Width >= 150);
    }

    [Fact]
    public void UnTableauEnregistreSeRelit()
    {
        string path = Path.Combine(Path.GetTempPath(), "jarvis-test-" + Guid.NewGuid() + ".board");
        try
        {
            var document = new BoardDocument
            {
                Title = "Relu",
                Shapes = [new BoardCircle { Id = "c", Center = new BoardPoint(300, 300), Radius = 80 }],
                Steps = [new BoardStep("Un cercle.", ["c"], [], [])],
            };

            BoardStore.Save(document, path);
            BoardDocument? read = BoardStore.Load(path);

            Assert.NotNull(read);
            Assert.Equal("Relu", read!.Title);
            Assert.Single(read.Shapes);
            Assert.Equal("c", read.Shapes[0].Id);
        }
        finally
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
    }
}
