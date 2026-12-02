namespace Jarvis.Core;

/// <summary>
/// L'historique d'un tableau : le document courant et les deux piles
/// d'annulation. Toute modification passe par ici, donc « Annuler » défait
/// aussi bien un trait qu'une forme déplacée ou supprimée — et la logique se
/// vérifie sans fenêtre.
/// </summary>
public sealed class BoardHistory
{
    private readonly Stack<BoardDocument> _past = new();
    private readonly Stack<BoardDocument> _future = new();

    /// <summary>Le document affiché.</summary>
    public BoardDocument Document { get; private set; } = BoardDocument.Empty;

    /// <summary>Nombre de modifications annulables.</summary>
    public int Edits => _past.Count;

    public bool CanUndo => _past.Count > 0;

    public bool CanRedo => _future.Count > 0;

    /// <summary>Remplace le document sans rien empiler (mise à jour d'affichage).</summary>
    public void Set(BoardDocument document) => Document = document;

    /// <summary>Remplace le document sans rien empiler : ouverture, envoi reçu.</summary>
    public void Reset(BoardDocument document)
    {
        _past.Clear();
        _future.Clear();
        Document = document;
    }

    /// <summary>Une modification de l'élève ou de Jarvis, annulable.</summary>
    public void Apply(BoardDocument document)
    {
        _past.Push(Document);
        _future.Clear();
        Document = document;
    }

    /// <summary>Revient à l'état précédent ; faux s'il n'y en a pas.</summary>
    public bool Undo()
    {
        if (_past.Count == 0)
        {
            return false;
        }
        _future.Push(Document);
        Document = _past.Pop();
        return true;
    }

    /// <summary>Refait la modification annulée ; faux s'il n'y en a pas.</summary>
    public bool Redo()
    {
        if (_future.Count == 0)
        {
            return false;
        }
        _past.Push(Document);
        Document = _future.Pop();
        return true;
    }
}
