using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Jarvis.Core;

namespace Jarvis.Ui;

/// <summary>
/// Contrôle de développement : pilote une vraie fenêtre avec la souris
/// (stylo, zoom, déplacement), puis deux fenêtres reliées par BoardShare.
/// </summary>
public static class SelfTest
{
    [StructLayout(LayoutKind.Sequential)]
    private struct MouseInput
    {
        public int Dx;
        public int Dy;
        public uint Data;
        public uint Flags;
        public uint Time;
        public IntPtr Extra;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Input
    {
        public uint Type;
        public MouseInput Mouse;
    }

    private const uint InputMouse = 0;
    private const uint LeftDown = 0x0002;
    private const uint LeftUp = 0x0004;
    private const uint Wheel = 0x0800;

    [DllImport("user32.dll")]
    private static extern uint SendInput(uint count, Input[] inputs, int size);

    [DllImport("user32.dll")]
    private static extern bool SetCursorPos(int x, int y);

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr window);

    public static async Task<string> RunAsync(string folder)
    {
        var report = new StringBuilder();
        WhiteboardWindow? first = null;
        WhiteboardWindow? second = null;
        BoardShare? host = null;
        BoardShare? client = null;
        try
        {
            first = Open(BoardTemplates.CarteMentale("Test interaction"), 90, 70, 900, 720);
            await Task.Delay(700);
            Focus(first);

            // 1. Stylo : vrai clic sur le bouton, vrai glissement sur le canevas.
            Click(first.ToolButton("pen"));
            await Task.Delay(250);
            BoardView board = first.Canvas;
            Point from = new(board.ActualWidth * 0.16, board.ActualHeight * 0.78);
            Point to = new(from.X + 150, from.Y - 55);
            Drag(board.PointToScreen(from), board.PointToScreen(to));
            await Task.Delay(350);
            int strokes = first.InkStrokeCount;
            report.AppendLine("stylo : " + strokes + " trait(s)");

            // 2. Zoom : molette au centre du tableau.
            Point center = board.PointToScreen(
                new Point(board.ActualWidth / 2, board.ActualHeight / 2));
            SetCursorPos((int)center.X, (int)center.Y);
            WheelAt(center, 120);
            await Task.Delay(300);
            double zoom = first.Zoom;
            report.AppendLine("zoom : " + Math.Round(zoom, 2));

            // 3. Déplacement : vraie pression sur le post-it central et glissement.
            Click(first.ToolButton("move"));
            await Task.Delay(250);
            double scale = Math.Min((board.ActualWidth - 90) / 1000, (board.ActualHeight - 90) / 600);
            scale = Math.Max(scale, 0.2);
            double left = (board.ActualWidth - 1000 * scale) / 2;
            double top = (board.ActualHeight - 600 * scale) / 2;
            Point note = board.PointToScreen(new Point(
                left + 500 * scale, top + 295 * scale));
            Drag(note, new Point(note.X + 70, note.Y + 35));
            await Task.Delay(350);
            int moved = first.Canvas.Moves.Count;
            report.AppendLine("déplacement : " + moved + " élément(s)");

            // 4. Partage : deuxième fenêtre sur le même canal réseau.
            second = Open(BoardTemplates.Frise("Seconde fenêtre"), 1000, 70, 820, 720);
            second.ShowScene(BoardTemplates.Frise("Seconde fenêtre"));
            second.SkipToEnd();
            await Task.Delay(500);

            host = new BoardShare();
            client = new BoardShare();
            first.AttachShare(host);
            second.AttachShare(client);
            host.Host(47997, localOnly: true);
            host.SendScene(first.Scene);
            await client.JoinAsync("127.0.0.1", host!.Code, 47997);
            await Task.Delay(700);
            report.AppendLine("scène reçue : " + second.Scene.Title);

            Focus(first);
            Click(first.ToolButton("pen"));
            await Task.Delay(200);
            int before = second.InkStrokeCount;
            from = new(board.ActualWidth * 0.3, board.ActualHeight * 0.7);
            Drag(board.PointToScreen(from),
                board.PointToScreen(new Point(from.X + 90, from.Y + 40)));
            await Task.Delay(700);
            report.AppendLine("trait distant : " + (second.InkStrokeCount - before));

            Click(first.ToolButton("move"));
            await Task.Delay(200);
            int distantMoves = second.Canvas.Moves.Count;
            note = board.PointToScreen(new Point(left + 500 * scale, top + 295 * scale));
            Drag(note, new Point(note.X + 40, note.Y + 20));
            await Task.Delay(700);
            report.AppendLine("déplacement distant : " + (second.Canvas.Moves.Count - distantMoves));

            Save(first, Path.Combine(folder, "ui-first.png"));
            Save(second, Path.Combine(folder, "ui-second.png"));
            report.AppendLine("captures : ui-first.png, ui-second.png");
        }
        catch (Exception ex)
        {
            report.AppendLine("échec : " + ex);
        }
        finally
        {
            host?.Dispose();
            client?.Dispose();
            second?.Close();
            first?.Close();
        }
        return report.ToString();
    }

    private static WhiteboardWindow Open(BoardScene scene, double left, double top,
        double width, double height)
    {
        var window = new WhiteboardWindow
        {
            WindowState = WindowState.Normal,
            WindowStartupLocation = WindowStartupLocation.Manual,
            Left = left,
            Top = top,
            Width = width,
            Height = height,
            Topmost = true,
            ShowInTaskbar = false,
        };
        window.ShowScene(scene);
        window.SkipToEnd();
        return window;
    }

    private static void Focus(Window window)
    {
        window.Activate();
        SetForegroundWindow(new WindowInteropHelper(window).Handle);
    }

    private static void Click(Button button)
    {
        Point point = button.PointToScreen(
            new Point(button.ActualWidth / 2, button.ActualHeight / 2));
        SetCursorPos((int)point.X, (int)point.Y);
        Send(LeftDown);
        Thread.Sleep(40);
        Send(LeftUp);
    }

    private static void Drag(Point from, Point to)
    {
        SetCursorPos((int)from.X, (int)from.Y);
        Send(LeftDown);
        Thread.Sleep(60);
        for (int step = 1; step <= 12; step++)
        {
            SetCursorPos(
                (int)(from.X + (to.X - from.X) * step / 12),
                (int)(from.Y + (to.Y - from.Y) * step / 12));
            Thread.Sleep(18);
        }
        Send(LeftUp);
    }

    private static void WheelAt(Point point, int delta)
    {
        SetCursorPos((int)point.X, (int)point.Y);
        var input = new Input
        {
            Type = InputMouse,
            Mouse = new MouseInput { Data = unchecked((uint)delta), Flags = Wheel },
        };
        SendInput(1, [input], Marshal.SizeOf<Input>());
    }

    private static void Send(uint flags)
    {
        var input = new Input
        {
            Type = InputMouse,
            Mouse = new MouseInput { Flags = flags },
        };
        SendInput(1, [input], Marshal.SizeOf<Input>());
    }

    private static void Save(FrameworkElement content, string path)
    {
        double dpi = VisualTreeHelper.GetDpi(content).DpiScaleX;
        var bitmap = new RenderTargetBitmap(
            (int)(content.ActualWidth * dpi), (int)(content.ActualHeight * dpi),
            96 * dpi, 96 * dpi, PixelFormats.Pbgra32);
        bitmap.Render(content);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using FileStream stream = File.Create(path);
        encoder.Save(stream);
    }
}
