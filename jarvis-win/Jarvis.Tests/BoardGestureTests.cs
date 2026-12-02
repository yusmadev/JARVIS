using Jarvis.Core;
using Jarvis.Ui;
using Xunit;

namespace Jarvis.Tests;

/// <summary>
/// Les gestes du tableau, dans la vraie fenêtre : on construit une BoardWindow,
/// on lui charge un document, puis on appelle le même code que la souris
/// (Press / DragTo / Release / EraseAt). Les événements de la surface passent
/// par le câblage de la fenêtre, l'historique aussi : rien n'est recâblé à la
/// main dans le test.
/// </summary>
public sealed class BoardGestureTests
{
    [Fact]
    public void LeStyloTracePuisLaGommeEffaceEtAnnulerRetablit()
    {
        WpfHost.Run(() =>
        {
            BoardWindow window = NewWindow();
            window.Surface.Tool = BoardTool.Pen;

            window.Surface.Press(new BoardPoint(100, 100));
            window.Surface.DragTo(new BoardPoint(140, 120));
            window.Surface.DragTo(new BoardPoint(180, 160));
            window.Surface.Release();

            BoardStroke stroke = Assert.Single(window.Document.Ink);
            Assert.Equal(3, stroke.Points.Count);
            Assert.False(stroke.Highlight);

            window.Surface.Tool = BoardTool.Eraser;
            Assert.True(window.Surface.EraseAt(new BoardPoint(140, 120)));
            Assert.Empty(window.Document.Ink);

            window.Undo();
            Assert.Single(window.Document.Ink);
            window.Redo();
            Assert.Empty(window.Document.Ink);
        });
    }

    [Fact]
    public void LeSurligneurTraceUnTraitLargeEtAnnulable()
    {
        WpfHost.Run(() =>
        {
            BoardWindow window = NewWindow();
            window.Surface.Tool = BoardTool.Highlighter;
            window.Surface.InkWidth = 14;

            window.Surface.Press(new BoardPoint(200, 200));
            window.Surface.DragTo(new BoardPoint(260, 210));
            window.Surface.Release();

            BoardStroke stroke = Assert.Single(window.Document.Ink);
            Assert.True(stroke.Highlight);
            Assert.Equal(14, stroke.Width);

            window.Undo();
            Assert.Empty(window.Document.Ink);
        });
    }

    [Fact]
    public void LeModeDeplacerBougeLaFormeSousLeDoigt()
    {
        WpfHost.Run(() =>
        {
            BoardWindow window = NewWindow();
            window.Surface.Tool = BoardTool.Move;

            // Le point « a » est posé en (300, 300) : on le saisit et on tire.
            Assert.True(window.Surface.Press(new BoardPoint(300, 300)));
            Assert.Equal("a", window.Surface.Selected);
            window.Surface.DragTo(new BoardPoint(350, 340));
            window.Surface.Release();

            BoardDot moved = Assert.IsType<BoardDot>(window.Document.Find("a"));
            Assert.Equal(350, moved.At.X, 3);
            Assert.Equal(340, moved.At.Y, 3);

            // Annuler remet la forme à sa place, rétablir la remet ailleurs.
            window.Undo();
            BoardDot back = Assert.IsType<BoardDot>(window.Document.Find("a"));
            Assert.Equal(300, back.At.X, 3);
            Assert.Equal(300, back.At.Y, 3);

            window.Redo();
            Assert.Equal(350, Assert.IsType<BoardDot>(window.Document.Find("a")).At.X, 3);
        });
    }

    [Fact]
    public void UnClicDansLeVideNeBougeRien()
    {
        WpfHost.Run(() =>
        {
            BoardWindow window = NewWindow();
            window.Surface.Tool = BoardTool.Move;

            Assert.False(window.Surface.Press(new BoardPoint(700, 500)));
            window.Surface.DragTo(new BoardPoint(760, 540));
            window.Surface.Release();

            Assert.Null(window.Surface.Selected);
            Assert.Equal(300, Assert.IsType<BoardDot>(window.Document.Find("a")).At.X, 3);

            // Rien n'a été modifié : annuler ne fait rien.
            window.Undo();
            Assert.Equal(300, Assert.IsType<BoardDot>(window.Document.Find("a")).At.X, 3);
        });
    }

    [Fact]
    public void LaGommeNeTouchePasAuxFormesDeJarvis()
    {
        WpfHost.Run(() =>
        {
            BoardWindow window = NewWindow();
            window.Surface.Tool = BoardTool.Eraser;

            Assert.False(window.Surface.EraseAt(new BoardPoint(300, 300)));
            Assert.NotNull(window.Document.Find("a"));
        });
    }

    /// <summary>La vraie fenêtre, chargée sans être affichée ni rejouée.</summary>
    private static BoardWindow NewWindow()
    {
        var window = new BoardWindow();
        window.Load(new BoardDocument
        {
            Title = "Gestes",
            Shapes = [new BoardDot { Id = "a", At = new BoardPoint(300, 300) }],
            Steps = [new BoardStep("", ["a"], [], [])],
        });
        return window;
    }
}
