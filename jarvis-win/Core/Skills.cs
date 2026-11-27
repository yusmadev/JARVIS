using System.IO;
using System.Text;

namespace Jarvis.Core;

/// <summary>Une compétence : une méthode de travail écrite en Markdown, modifiable par l'élève.</summary>
public sealed record Skill(string Name, string Description, string[] Keywords, string Body, string File);

/// <summary>
/// Les compétences de Jarvis : un dossier de fichiers Markdown. Chacune décrit
/// une méthode ; celles dont les mots-clés apparaissent dans la question sont
/// ajoutées au prompt, et le modèle peut lire toutes les autres à la demande.
/// </summary>
public sealed class Skills
{
    public static string Folder => Path.Combine(AppConfig.Folder, "skills");

    /// <summary>Écrites au premier lancement, ensuite l'élève les modifie comme il veut.</summary>
    private static readonly (string File, string Content)[] Builtins =
    [
        ("presentation.md", """
            ---
            nom: presentation
            description: Préparer un exposé ou un diaporama avec un plan solide
            mots-cles: exposé, expose, présentation, presentation, diaporama, powerpoint, power point, slide, oral
            ---

            Quand l'élève prépare un exposé ou un diaporama :

            - Commence par une phrase unique qui donne l'idée principale.
            - Propose un plan de 5 à 8 diapositives, une idée par diapositive, un titre de moins de six mots.
            - Sur chaque diapositive : trois puces au maximum, douze mots par puce. Ce qui se dit à l'oral va dans les notes, pas sur la diapositive.
            - Prévois une ouverture (titre et accroche) et une conclusion (ce qu'il faut retenir).
            - Termine par les sources et une question ouverte pour la classe.
            - Donne les consignes dans l'ordre du travail : plan, contenu, visuels, répétition à voix haute.
            """),
        ("revision.md", """
            ---
            nom: revision
            description: Construire une fiche de révision qui sert vraiment
            mots-cles: réviser, reviser, révision, revision, fiche, contrôle, controle, évaluation, evaluation, brevet
            ---

            Pour une révision :

            - Demande d'abord la matière, le chapitre et la date du contrôle.
            - Fais une fiche d'une page : notions, formules, dates, vocabulaire, puis trois erreurs classiques.
            - Pose trois questions courtes pour vérifier la compréhension, et corrige les réponses.
            - Propose un planning réaliste sur les jours restants, en commençant par ce qui est fragile.
            - Termine par un moyen de s'auto-évaluer sans regarder la fiche.
            """),
        ("explication.md", """
            ---
            nom: explication
            description: Expliquer un cours avec des mots simples et un exemple
            mots-cles: explique, expliquer, comprendre, je comprends pas, cours, définition, definition, méthode, methode
            ---

            Pour expliquer :

            - Donne l'idée essentielle en une phrase, puis un exemple concret de la vie de tous les jours.
            - Décompose en deux ou trois étapes numérotées, sans jargon non défini.
            - Signale l'erreur que font la plupart des élèves sur ce point.
            - Termine par une question simple pour vérifier que l'élève a suivi.
            """),
        ("fiche-lecture.md", """
            ---
            nom: fiche-lecture
            description: Analyser un texte en français sans réciter le cours
            mots-cles: lecture, texte, roman, poème, poeme, théâtre, theatre, extrait, commentaire, figure de style, procédé, procédés
            ---

            Pour analyser un texte :

            - Nomme le genre, l'auteur et la situation du passage en une phrase.
            - Dégage l'idée principale, puis deux citations courtes exactes qui la prouvent.
            - Pour chaque citation, nomme le procédé (comparaison, métaphore, rythme, champ lexical) et l'effet produit.
            - Relie toujours le procédé à l'intention de l'auteur, pas à une impression vague.
            - Termine par un plan de réponse en deux parties, avec une phrase de transition.
            """),
        ("croquis.md", """
            ---
            nom: croquis
            description: Construire un croquis ou une carte avec une vraie légende
            mots-cles: croquis, carte, géographie, geographie, légende, legende, territoire, aménagement, amenagement, paysage
            ---

            Pour un croquis de géographie :

            - Commence par un titre qui répond à une question, pas par un thème.
            - Place l'orientation et l'échelle avant tout figuré.
            - Choisis trois à cinq figurés seulement (aplats, hachures, points, flèches) et explique chacun dans la légende.
            - Organise la légende en parties qui racontent une idée, pas en liste de lieux.
            - Termine par une phrase de synthèse qui répond au sujet.
            """),
        ("schema-sciences.md", """
            ---
            nom: schema-sciences
            description: Faire un schéma scientifique légendé et juste
            mots-cles: schéma, schema, svt, biologie, cellule, cycle, physique, chimie, molécule, molecule, expérience, experience, force
            ---

            Pour un schéma en sciences :

            - Donne un titre qui précise l'objet et l'échelle (cellule, organe, montage, force).
            - Dessine grand, au crayon, avec des traits fins et des flèches pour les relations.
            - Légende chaque élément par un trait horizontal, sans croiser les traits.
            - Écris les grandeurs avec leur unité et les symboles normalisés.
            - Termine par ce qu'on observe et ce qu'on peut en conclure.
            """),
        ("langues.md", """
            ---
            nom: langues
            description: Apprendre du vocabulaire et des phrases utiles en langue
            mots-cles: anglais, espagnol, allemand, italien, vocabulaire, mot, mots, phrase, traduction, conjugaison
            ---

            Pour une langue vivante :

            - Donne le mot ou la règle, sa prononciation simplifiée et un exemple en contexte.
            - Ajoute deux phrases modèles courtes que l'élève peut réutiliser à l'oral.
            - Signale le faux ami ou l'erreur de conjugaison la plus fréquente.
            - Termine par un mini-quiz de trois questions, réponses cachées sous « Réponses ».
            """),
    ];

    public IReadOnlyList<Skill> All { get; private set; } = [];

    public Skills()
    {
        EnsureFolder();
        Load();
    }

    /// <summary>
    /// Crée le dossier et les compétences d'exemple, sans jamais écraser un
    /// fichier existant. Le marqueur empêche de ressusciter une compétence que
    /// l'élève a supprimée, tout en ajoutant les nouvelles d'une mise à jour.
    /// </summary>
    public static void EnsureFolder()
    {
        try
        {
            Directory.CreateDirectory(Folder);
            string marker = Path.Combine(Folder, ".seeded");
            bool fresh = !Directory.EnumerateFiles(Folder, "*.md").Any();
            if (!fresh && File.Exists(marker))
            {
                return;
            }
            foreach ((string name, string content) in Builtins)
            {
                string path = Path.Combine(Folder, name);
                if (!File.Exists(path))
                {
                    File.WriteAllText(path, content);
                }
            }
            File.WriteAllText(marker, string.Join('\n', Builtins.Select(item => item.File)) + "\n");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Dossier inaccessible : Jarvis travaille simplement sans compétence.
        }
    }

    public void Load()
    {
        var found = new List<Skill>();
        try
        {
            if (Directory.Exists(Folder))
            {
                foreach (string file in Directory.EnumerateFiles(Folder, "*.md").OrderBy(name => name))
                {
                    Skill? skill = Parse(file);
                    if (skill is not null)
                    {
                        found.Add(skill);
                    }
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // On garde ce qui a déjà été lu.
        }
        All = found;
    }

    private static Skill? Parse(string path)
    {
        string text;
        try
        {
            text = File.ReadAllText(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }

        string name = Path.GetFileNameWithoutExtension(path);
        string description = "";
        string[] keywords = [name.ToLowerInvariant()];
        string body = text;

        if (text.StartsWith("---", StringComparison.Ordinal))
        {
            int end = text.IndexOf("\n---", 3, StringComparison.Ordinal);
            if (end > 0)
            {
                string header = text[3..end];
                body = text[(end + 4)..].TrimStart('\r', '\n');
                foreach (string line in header.Split('\n'))
                {
                    int colon = line.IndexOf(':');
                    if (colon <= 0)
                    {
                        continue;
                    }
                    string key = line[..colon].Trim().ToLowerInvariant();
                    string value = line[(colon + 1)..].Trim();
                    switch (key)
                    {
                        case "nom" or "name" when value.Length > 0:
                            name = value;
                            break;
                        case "description":
                            description = value;
                            break;
                        case "mots-cles" or "mots-clés" or "keywords":
                            keywords = value
                                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                                .Select(word => word.ToLowerInvariant())
                                .ToArray();
                            break;
                    }
                }
            }
        }

        return new Skill(name, description, keywords, body.Trim(), path);
    }

    /// <summary>Les compétences dont un mot-clé apparaît dans la question.</summary>
    public IReadOnlyList<Skill> Match(string question)
    {
        string plain = question.ToLowerInvariant();
        return All
            .Where(skill => skill.Keywords.Any(keyword =>
                keyword.Length > 1 && plain.Contains(keyword, StringComparison.Ordinal)))
            .ToList();
    }

    /// <summary>Le texte ajouté au prompt pour cette question (vide si rien ne correspond).</summary>
    public string PromptFor(string question)
    {
        IReadOnlyList<Skill> matched = Match(question);
        if (matched.Count == 0)
        {
            return "";
        }
        var text = new StringBuilder();
        foreach (Skill skill in matched.Take(2))
        {
            text.AppendLine($"Compétence « {skill.Name} » :");
            text.AppendLine(skill.Body);
            text.AppendLine();
        }
        string result = text.ToString().Trim();
        return result.Length <= 2600 ? result : result[..2599] + "…";
    }

    public string Describe() => All.Count == 0
        ? $"Aucune compétence installée ({Folder})."
        : string.Join("\n", All.Select(skill =>
            "- " + skill.Name + (skill.Description.Length > 0 ? " : " + skill.Description : "")));

    public string Read(string name)
    {
        Skill? skill = All.FirstOrDefault(item =>
                           string.Equals(item.Name, name, StringComparison.OrdinalIgnoreCase)) ??
                       All.FirstOrDefault(item =>
                           string.Equals(Path.GetFileNameWithoutExtension(item.File), name,
                               StringComparison.OrdinalIgnoreCase));
        return skill is null
            ? $"Compétence inconnue : {name}. Disponibles : {string.Join(", ", All.Select(item => item.Name))}."
            : $"{skill.Name} :\n{skill.Body}";
    }
}
