using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using Windows.Storage;
using Windows.Storage.Streams;

namespace Jarvis.Core;

/// <summary>Lit le texte d'une photo. Une interface, pour que les tests n'aient pas besoin d'yeux.</summary>
public interface ICourseOcr
{
    Task<string> ReadAsync(string path, CancellationToken token = default);
}

/// <summary>
/// L'OCR de Windows : aucune clé, aucun service, les langues déjà installées.
/// Sans module de langue, la lecture renvoie une chaîne vide et l'import
/// explique quoi installer.
/// </summary>
public sealed class WindowsCourseOcr : ICourseOcr
{
    public static bool Available => OcrEngine.AvailableRecognizerLanguages.Count > 0;

    public async Task<string> ReadAsync(string path, CancellationToken token = default)
    {
        if (!Available)
        {
            return "";
        }

        StorageFile file = await StorageFile.GetFileFromPathAsync(Path.GetFullPath(path)).AsTask(token);
        using IRandomAccessStream stream = await file.OpenAsync(FileAccessMode.Read).AsTask(token);
        BitmapDecoder decoder = await BitmapDecoder.CreateAsync(stream).AsTask(token);
        using SoftwareBitmap bitmap = await decoder.GetSoftwareBitmapAsync().AsTask(token);

        OcrEngine? engine = OcrEngine.TryCreateFromUserProfileLanguages();
        if (engine is null)
        {
            engine = OcrEngine.TryCreateFromLanguage(OcrEngine.AvailableRecognizerLanguages[0]);
        }
        if (engine is null)
        {
            return "";
        }

        OcrResult result = await engine.RecognizeAsync(bitmap).AsTask(token);
        return result.Text ?? "";
    }
}
