using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Jarvis.Core.Ent;

namespace Jarvis.Core;

/// <summary>
/// Les outils que Jarvis peut appeler lui-même : emploi du temps, devoirs,
/// Moodle, notes. Le modèle voit leur description et décide quand s'en servir,
/// au lieu de recevoir des données devinées à partir de mots-clés.
/// </summary>
public sealed class ToolBox(EntService ent, MoodleClient moodle, Brain brain, AppConfig config,
    Skills? skills = null, McpHost? mcp = null)
{
    private static readonly HashSet<string> ComputerNames = new(StringComparer.Ordinal)
    {
        "lancer_application", "fermer_application", "ouvrir_fichier", "chercher_fichiers",
        "lire_fichier", "ecrire_fichier", "presse_papiers", "fenetres", "capture_ecran",
        "cliquer_texte", "cliquer", "taper_texte", "appuyer_touches", "executer_commande",
        "alimenter",
    };

    /// <summary>La liste d'outils envoyée au modèle, sans le contrôle si l'élève l'a coupé.</summary>
    public static string SchemaFor(bool computer)
    {
        if (computer)
        {
            return Schema;
        }
        JsonNode? root = JsonNode.Parse(Schema);
        if (root is JsonArray tools)
        {
            for (int index = tools.Count - 1; index >= 0; index--)
            {
                if (tools[index]?["function"]?["name"]?.GetValue<string>() is string name &&
                    ComputerNames.Contains(name))
                {
                    tools.RemoveAt(index);
                }
            }
        }
        return root?.ToJsonString() ?? Schema;
    }

    /// <summary>Les outils envoyés au modèle : les nôtres, plus ceux des connecteurs MCP branchés.</summary>
    public string ToolsSchema(bool computer)
    {
        // Un connecteur MCP agit sur l'ordinateur comme les autres outils :
        // contrôle coupé, il disparaît du schéma avec eux.
        if (!computer || mcp is null || mcp.Tools.Count == 0)
        {
            return SchemaFor(computer);
        }
        JsonArray all = JsonNode.Parse(SchemaFor(computer)) as JsonArray ?? [];
        foreach (McpHost.McpTool tool in mcp.Tools)
        {
            JsonNode? parameters = null;
            try
            {
                parameters = JsonNode.Parse(tool.ParametersJson);
            }
            catch (JsonException)
            {
                // Schéma illisible : on demande un objet vide plutôt que de perdre l'outil.
            }
            all.Add(new JsonObject
            {
                ["type"] = "function",
                ["function"] = new JsonObject
                {
                    ["name"] = tool.ToolName,
                    ["description"] = $"[{tool.Server}] {tool.Description}",
                    ["parameters"] = parameters ?? new JsonObject
                    {
                        ["type"] = "object",
                        ["properties"] = new JsonObject(),
                        ["required"] = new JsonArray(),
                    },
                },
            });
        }
        return all.ToJsonString();
    }

    /// <summary>Description JSON des outils, au format attendu par les API compatibles OpenAI.</summary>
    public const string Schema = """
        [
          {
            "type": "function",
            "function": {
              "name": "emploi_du_temps",
              "description": "Cours de la semaine publiés par l'ENT : jours, horaires, matières, salles, cours annulés.",
              "parameters": {
                "type": "object",
                "properties": {
                  "date": { "type": "string", "description": "Jour de référence au format AAAA-MM-JJ ; vide pour aujourd'hui." }
                },
                "required": []
              }
            }
          },
          {
            "type": "function",
            "function": {
              "name": "devoirs_ent",
              "description": "Devoirs du cahier de textes de l'ENT, avec matière, consigne et date de remise.",
              "parameters": {
                "type": "object",
                "properties": {
                  "jours": { "type": "integer", "description": "Fenêtre en jours à partir d'aujourd'hui (défaut 21)." }
                },
                "required": []
              }
            }
          },
          {
            "type": "function",
            "function": {
              "name": "devoir_fait",
              "description": "Marque un devoir du cahier de textes comme fait (ou à refaire) dans Mon Bureau Numérique. À appeler dès que l'élève dit qu'il a fait un devoir, avant de répondre.",
              "parameters": {
                "type": "object",
                "properties": {
                  "devoir": { "type": "string", "description": "Titre du devoir, matière, ou identifiant renvoyé par devoirs_ent." },
                  "fait": { "type": "boolean", "description": "true pour marquer fait (défaut), false pour remettre à faire." }
                },
                "required": ["devoir"]
              }
            }
          },
          {
            "type": "function",
            "function": {
              "name": "moodle_echeances",
              "description": "Échéances Moodle : devoirs à rendre, quiz, ateliers, avec leur date.",
              "parameters": {
                "type": "object",
                "properties": {
                  "jours": { "type": "integer", "description": "Fenêtre en jours (défaut 30)." }
                },
                "required": []
              }
            }
          },
          {
            "type": "function",
            "function": {
              "name": "moodle_cours",
              "description": "Liste des cours Moodle où l'élève est inscrit.",
              "parameters": { "type": "object", "properties": {}, "required": [] }
            }
          },
          {
            "type": "function",
            "function": {
              "name": "notes_personnelles",
              "description": "Cherche dans le coffre de notes et le journal des échanges (mémoire longue de Jarvis).",
              "parameters": {
                "type": "object",
                "properties": {
                  "recherche": { "type": "string", "description": "Mots à retrouver dans les notes." }
                },
                "required": ["recherche"]
              }
            }
          },
          {
            "type": "function",
            "function": {
              "name": "competences",
              "description": "Liste les compétences de Jarvis : des méthodes de travail écrites en Markdown dans le dossier skills de l'élève.",
              "parameters": { "type": "object", "properties": {}, "required": [] }
            }
          },
          {
            "type": "function",
            "function": {
              "name": "lire_competence",
              "description": "Lit le texte complet d'une compétence par son nom (méthode de travail détaillée).",
              "parameters": {
                "type": "object",
                "properties": { "nom": { "type": "string", "description": "Nom de la compétence." } },
                "required": ["nom"]
              }
            }
          },
          {
            "type": "function",
            "function": {
              "name": "lancer_application",
              "description": "Lance une application ou un site (chrome, word, excel, bloc-notes, calculatrice, explorateur, paramètres, spotify, terminal, ou une adresse web).",
              "parameters": {
                "type": "object",
                "properties": { "nom": { "type": "string", "description": "Nom de l'application ou URL." } },
                "required": ["nom"]
              }
            }
          },
          {
            "type": "function",
            "function": {
              "name": "fermer_application",
              "description": "Ferme une application et ses fenêtres. Demande une confirmation à l'élève.",
              "parameters": {
                "type": "object",
                "properties": { "nom": { "type": "string", "description": "Nom de l'application à fermer." } },
                "required": ["nom"]
              }
            }
          },
          {
            "type": "function",
            "function": {
              "name": "ouvrir_fichier",
              "description": "Ouvre un fichier ou un dossier avec l'application par défaut de Windows.",
              "parameters": {
                "type": "object",
                "properties": { "chemin": { "type": "string", "description": "Chemin du fichier ou dossier." } },
                "required": ["chemin"]
              }
            }
          },
          {
            "type": "function",
            "function": {
              "name": "chercher_fichiers",
              "description": "Cherche des fichiers par morceau de nom dans le profil de l'élève (Bureau, Documents, Téléchargements).",
              "parameters": {
                "type": "object",
                "properties": {
                  "motif": { "type": "string", "description": "Morceau du nom du fichier." },
                  "dossier": { "type": "string", "description": "Dossier de départ ; vide = profil utilisateur." }
                },
                "required": ["motif"]
              }
            }
          },
          {
            "type": "function",
            "function": {
              "name": "lire_fichier",
              "description": "Lit le contenu texte d'un fichier (max 300 Ko).",
              "parameters": {
                "type": "object",
                "properties": { "chemin": { "type": "string", "description": "Chemin du fichier." } },
                "required": ["chemin"]
              }
            }
          },
          {
            "type": "function",
            "function": {
              "name": "ecrire_fichier",
              "description": "Écrit un fichier texte. Demande une confirmation à l'élève ; jamais dans Windows ni Program Files.",
              "parameters": {
                "type": "object",
                "properties": {
                  "chemin": { "type": "string", "description": "Chemin du fichier à écrire." },
                  "contenu": { "type": "string", "description": "Texte complet du fichier." }
                },
                "required": ["chemin", "contenu"]
              }
            }
          },
          {
            "type": "function",
            "function": {
              "name": "presse_papiers",
              "description": "Lit ou remplace le presse-papiers de Windows.",
              "parameters": {
                "type": "object",
                "properties": {
                  "action": { "type": "string", "enum": ["lire", "ecrire"], "description": "lire ou ecrire." },
                  "texte": { "type": "string", "description": "Texte à copier quand action = ecrire." }
                },
                "required": ["action"]
              }
            }
          },
          {
            "type": "function",
            "function": {
              "name": "fenetres",
              "description": "Liste les fenêtres visibles : titre, application, taille et position.",
              "parameters": { "type": "object", "properties": {}, "required": [] }
            }
          },
          {
            "type": "function",
            "function": {
              "name": "capture_ecran",
              "description": "Prend une capture de l'écran, l'enregistre et renvoie le texte reconnu (OCR) : sert à lire ce qui est affiché.",
              "parameters": { "type": "object", "properties": {}, "required": [] }
            }
          },
          {
            "type": "function",
            "function": {
              "name": "cliquer_texte",
              "description": "Clique sur un bouton ou un lien dont le texte est visible dans la fenêtre active.",
              "parameters": {
                "type": "object",
                "properties": { "texte": { "type": "string", "description": "Libellé exact de l'élément à cliquer." } },
                "required": ["texte"]
              }
            }
          },
          {
            "type": "function",
            "function": {
              "name": "cliquer",
              "description": "Clique à des coordonnées de l'écran.",
              "parameters": {
                "type": "object",
                "properties": {
                  "x": { "type": "integer", "description": "Abscisse en pixels." },
                  "y": { "type": "integer", "description": "Ordonnée en pixels." },
                  "bouton": { "type": "string", "enum": ["gauche", "droit"], "description": "Bouton de la souris." }
                },
                "required": ["x", "y"]
              }
            }
          },
          {
            "type": "function",
            "function": {
              "name": "taper_texte",
              "description": "Tape du texte au clavier dans la fenêtre active.",
              "parameters": {
                "type": "object",
                "properties": { "texte": { "type": "string", "description": "Texte à taper." } },
                "required": ["texte"]
              }
            }
          },
          {
            "type": "function",
            "function": {
              "name": "appuyer_touches",
              "description": "Envoie une combinaison de touches (ctrl+s, alt+f4, entree, echap…).",
              "parameters": {
                "type": "object",
                "properties": { "touches": { "type": "string", "description": "Combinaison avec + entre les touches." } },
                "required": ["touches"]
              }
            }
          },
          {
            "type": "function",
            "function": {
              "name": "executer_commande",
              "description": "Exécute une commande Windows et renvoie sa sortie. Demande une confirmation à l'élève.",
              "parameters": {
                "type": "object",
                "properties": { "commande": { "type": "string", "description": "Commande à exécuter." } },
                "required": ["commande"]
              }
            }
          },
          {
            "type": "function",
            "function": {
              "name": "alimenter",
              "description": "Redémarre ou éteint l'ordinateur (30 s de délai), ou annule. Demande une confirmation.",
              "parameters": {
                "type": "object",
                "properties": {
                  "action": { "type": "string", "enum": ["redemarrer", "eteindre", "annuler"] }
                },
                "required": ["action"]
              }
            }
          },
          {
            "type": "function",
            "function": {
              "name": "tableau",
              "description": "Règle absolue pour Pythagore : un triangle seul ne suffit JAMAIS. Construis les trois carrés avec le type « carre » (un par côté), et donne à chacun son « label » (a^2, b^2, c^2), centré automatiquement. Pour l'hypoténuse BC, donne x1,y1 = B, x2,y2 = C et x3,y3 = A : le carré est alors collé à BC. N'utilise pas « polygone » pour un carré. À appeler dans toutes les matières dès que l'élève mentionne le tableau, un dessin, un schéma, une figure, une chronologie, une carte mentale, un graphique, ou demande une explication visuelle : maths (géométrie, fonctions, Pythagore), histoire et géo (frise, acteurs, croquis, légende), SVT et physique (schéma légendé, cycle, forces), français et langues (phrase annotée, carte d'idées), économie (flowchart). Dessine une explication sur le tableau blanc, comme un professeur : la figure se construit élément par élément, chaque élément apparaissant quand tu prononces sa phrase. Zone de dessin 1000 × 600 (x vers la droite, y vers le bas). Décris d'abord les éléments, puis les étapes : chaque étape a une phrase courte (dit) et les identifiants des éléments qui apparaissent (montre). Un seul élément nouveau par étape, sinon l'élève ne suit pas. Types : point (x1,y1) ; segment, droite, fleche (x1,y1 vers x2,y2) ; cercle (x1,y1 centre, r) ; rectangle (x1,y1 vers x2,y2) ; carre (côté A x1,y1 vers B x2,y2, construit du côté opposé au point x3,y3 — obligatoire pour le carré de l'hypoténuse : A et B sont les deux extrémités de l'hypoténuse, x3,y3 le sommet opposé du triangle ; label = libellé centré, par exemple a^2) ; polygone (points [[x,y],...], rempli) ; aire (polygone plein) ; angle (sommet x1,y1, rayons vers x2,y2 et x3,y3) ; texte (x1,y1, texte, taille) ; note (post-it x1,y1 coin haut-gauche, x2,y2 coin bas-droit, texte, couleur ; le texte est replié, idéal pour une idée, un acteur, une définition) ; image (cadre x1,y1 vers x2,y2, src = URL http(s) ou chemin local, credit) ; courbe (zone x1,y1 vers x2,y2, expression en x, de, a). Couleurs : bleu, vert, orange, violet, rouge, gris, encre. Exemple d'étape : {\"dit\": \"Je trace le côté BC.\", \"montre\": [\"bc\"], \"focus\": [\"bc\"]}.",
              "parameters": {
                "type": "object",
                "properties": {
                  "titre": { "type": "string", "description": "Titre court du tableau." },
                  "elements": {
                    "type": "array",
                    "description": "Éléments de la figure, chacun avec un identifiant unique.",
                    "items": {
                      "type": "object",
                      "properties": {
                        "id": { "type": "string", "description": "Identifiant court, par exemple bc ou angle_a." },
                        "type": { "type": "string", "enum": ["point", "segment", "droite", "fleche", "cercle", "rectangle", "carre", "polygone", "aire", "angle", "texte", "note", "image", "courbe"] },
                        "x1": { "type": "number" },
                        "y1": { "type": "number" },
                        "x2": { "type": "number" },
                        "y2": { "type": "number" },
                        "x3": { "type": "number" },
                        "y3": { "type": "number" },
                        "r": { "type": "number", "description": "Rayon d'un cercle." },
                        "points": { "type": "array", "items": { "type": "array", "items": { "type": "number" } }, "description": "Sommets d'un polygone : [[x,y],...]" },
                        "texte": { "type": "string", "description": "Texte à écrire (x^2 pour un exposant, H_2O pour un indice)." },
                        "label": { "type": "string", "description": "Libellé centré automatiquement dans la forme, par exemple a^2 pour un carré." },
                        "src": { "type": "string", "description": "Image : URL http(s) ou chemin d'un fichier local." },
                        "credit": { "type": "string", "description": "Crédit ou licence de l'image, affiché en petit." },
                        "taille": { "type": "number", "description": "Taille du texte, 20 par défaut, 32 pour un titre." },
                        "couleur": { "type": "string" },
                        "rempli": { "type": "boolean" },
                        "pointille": { "type": "boolean" },
                        "epaisseur": { "type": "number" },
                        "expression": { "type": "string", "description": "Pour une courbe : f(x), par exemple x^2 - 2x." },
                        "de": { "type": "number", "description": "Début de l'intervalle de la courbe." },
                        "a": { "type": "number", "description": "Fin de l'intervalle de la courbe." }
                      },
                      "required": ["id", "type"]
                    }
                  },
                  "etapes": {
                    "type": "array",
                    "description": "Étapes de l'explication, dans l'ordre. Une phrase et ce qui apparaît.",
                    "items": {
                      "type": "object",
                      "properties": {
                        "dit": { "type": "string", "description": "Phrase courte à prononcer, en français naturel." },
                        "montre": { "type": "array", "items": { "type": "string" }, "description": "Identifiants des éléments à faire apparaître." },
                        "efface": { "type": "array", "items": { "type": "string" }, "description": "Identifiants à retirer du tableau." },
                        "focus": { "type": "array", "items": { "type": "string" }, "description": "Élément que le crayon désigne pendant la phrase." }
                      },
                      "required": ["dit"]
                    }
                  }
                },
                "required": ["titre"]
              }
            }
          }
        ]
        """;

    /// <summary>Exécute un outil et renvoie un texte court, lisible par le modèle.</summary>
    public async Task<string> RunAsync(string name, string argumentsJson, CancellationToken token = default)
    {
        if (!config.Control.Enabled &&
            (ComputerNames.Contains(name) || name.StartsWith("mcp_", StringComparison.Ordinal)))
        {
            return "Le contrôle de l'ordinateur est désactivé dans les Réglages (section Ordinateur) : " +
                   "les connecteurs MCP sont coupés eux aussi.";
        }
        try
        {
            using JsonDocument? args = string.IsNullOrWhiteSpace(argumentsJson)
                ? null
                : JsonDocument.Parse(argumentsJson);
            JsonElement root = args?.RootElement ?? default;

            return name switch
            {
                "emploi_du_temps" => await ScheduleAsync(Text(root, "date"), token),
                "devoirs_ent" => await HomeworkAsync(Number(root, "jours", 21), token),
                "devoir_fait" => await MarkHomeworkAsync(Text(root, "devoir"), Bool(root, "fait", true), token),
                "moodle_echeances" => await MoodleTasksAsync(Number(root, "jours", 30), token),
                "moodle_cours" => await MoodleCoursesAsync(token),
                "notes_personnelles" => Notes(root),
                "competences" => SkillsText(),
                "lire_competence" => ReadSkill(Text(root, "nom")),
                "lancer_application" => ComputerTools.Launch(Text(root, "nom")),
                "fermer_application" => ComputerTools.Close(Text(root, "nom")),
                "ouvrir_fichier" => ComputerTools.Open(Text(root, "chemin")),
                "chercher_fichiers" => ComputerTools.Search(Text(root, "motif"), Text(root, "dossier")),
                "lire_fichier" => ComputerTools.Read(Text(root, "chemin")),
                "ecrire_fichier" => ComputerTools.Write(Text(root, "chemin"), Text(root, "contenu")),
                "presse_papiers" => ComputerTools.Clipboard(Text(root, "action"), Text(root, "texte")),
                "fenetres" => ComputerTools.ListWindows(),
                "capture_ecran" => await ComputerTools.CaptureAsync(),
                "cliquer_texte" => ComputerTools.Click(Text(root, "texte")),
                "cliquer" => ComputerTools.ClickAt(Number(root, "x", -1), Number(root, "y", -1),
                    Text(root, "bouton")),
                "taper_texte" => ComputerTools.Type(Text(root, "texte")),
                "appuyer_touches" => ComputerTools.Keys(Text(root, "touches")),
                "executer_commande" => await ComputerTools.CommandAsync(Text(root, "commande"), token),
                "alimenter" => ComputerTools.Power(Text(root, "action")),
                "tableau" => ShowBoard(root),
                _ when name.StartsWith("mcp_", StringComparison.Ordinal) => mcp is null
                    ? "Aucun connecteur MCP n'est branché (Réglages → Compétences et connecteurs)."
                    : await mcp.CallAsync(name, argumentsJson, token),
                _ => "Outil inconnu : " + name + ".",
            };
        }
        catch (EntAuthException ex)
        {
            // Un refus d'écriture ou une panne doit remonter tel quel : dire
            // « reconnecte-toi » alors que la session est valide tromperait l'élève.
            return ex.Message.Contains("Connecte-toi", StringComparison.OrdinalIgnoreCase) ||
                   ex.Message.Contains("connecté", StringComparison.OrdinalIgnoreCase)
                ? "L'ENT n'est pas connecté. Demande à l'élève de se connecter dans Réglages → Mon ENT."
                : ex.Message;
        }
        catch (Exception ex)
        {
            return "Erreur de l'outil " + name + " : " + ex.Message;
        }
    }

    /// <summary>Vérification de développement : lit les arguments de « tableau » comme le modèle.</summary>
    public static string BoardForCheck(string json)
    {
        using JsonDocument document = JsonDocument.Parse(json);
        return ShowBoard(document.RootElement);
    }

    /// <summary>
    /// Certains modèles dessinent en unités mathématiques (0 à 4) au lieu de la
    /// zone 1000 × 600 : sans remise à l'échelle, la figure tient dans un point
    /// du coin. On l'agrandit et on la centre quand les coordonnées sont petites.
    /// </summary>
    private static void FitCanvas(List<BoardElement> elements)
    {
        double minX = double.MaxValue, minY = double.MaxValue, maxX = double.MinValue, maxY = double.MinValue;
        void Take(double x, double y)
        {
            if (!double.IsFinite(x) || !double.IsFinite(y))
            {
                return;
            }
            minX = Math.Min(minX, x);
            minY = Math.Min(minY, y);
            maxX = Math.Max(maxX, x);
            maxY = Math.Max(maxY, y);
        }

        foreach (BoardElement element in elements)
        {
            // Une courbe a déjà sa zone en pixels.
            if (element.Kind == "courbe")
            {
                continue;
            }
            Take(element.X1, element.Y1);
            // Seuls les types qui utilisent réellement x2/y2 (et x3/y3) comptent :
            // un point a x2 = 0 par défaut, ce qui faussait toute la zone.
            if (element.Kind is "segment" or "droite" or "fleche" or "rectangle" or "note" or "courbe")
            {
                Take(element.X2, element.Y2);
            }
            if (element.Kind == "angle")
            {
                Take(element.X2, element.Y2);
                Take(element.X3, element.Y3);
            }
            if (element.Kind == "cercle")
            {
                Take(element.X1 - element.Radius, element.Y1 - element.Radius);
                Take(element.X1 + element.Radius, element.Y1 + element.Radius);
            }
            foreach (BoardPoint point in element.Points)
            {
                Take(point.X, point.Y);
            }
        }
        if (maxX == double.MinValue || maxY == double.MinValue)
        {
            return;
        }

        bool tiny = maxX <= 24 && maxY <= 24;
        bool outside = minX < 10 || minY < 10 || maxX > 990 || maxY > 590;
        if (!tiny && !outside)
        {
            return;
        }

        double spanX = Math.Max(maxX - minX, 1e-6);
        double spanY = Math.Max(maxY - minY, 1e-6);
        // Petites coordonnées (unités mathématiques) : on agrandit. Figure qui
        // déborde ou part dans le négatif : on la ramène dans la zone.
        double scale = tiny
            ? Math.Min(820 / spanX, 460 / spanY)
            : Math.Min(1, Math.Min(900 / spanX, 540 / spanY));
        if (scale < 0.08 || (tiny && scale < 8))
        {
            return;
        }
        double left = 90 + (820 - spanX * scale) / 2;
        double top = 70 + (460 - spanY * scale) / 2;

        var fitted = new List<BoardElement>(elements.Count);
        foreach (BoardElement element in elements)
        {
            if (element.Kind == "courbe")
            {
                fitted.Add(element);
                continue;
            }
            fitted.Add(element with
            {
                X1 = left + (element.X1 - minX) * scale,
                Y1 = top + (element.Y1 - minY) * scale,
                X2 = left + (element.X2 - minX) * scale,
                Y2 = top + (element.Y2 - minY) * scale,
                X3 = left + (element.X3 - minX) * scale,
                Y3 = top + (element.Y3 - minY) * scale,
                Radius = element.Radius > 0 && element.Radius < 20
                    ? Math.Min(element.Radius * scale, 240)
                    : element.Radius,
                Points = element.Points.Select(point => new BoardPoint(
                    left + (point.X - minX) * scale,
                    top + (point.Y - minY) * scale)).ToList(),
            });
        }
        elements.Clear();
        elements.AddRange(fitted);
    }

    /// <summary>
    /// Le tableau blanc : le modèle décrit une scène (des éléments) et des étapes
    /// (une phrase, ce qui apparaît). Le format « lignes + fonctions » reste lu.
    /// </summary>
    private static string ShowBoard(JsonElement root)
    {
        if (Board.Show is null)
        {
            return "Le tableau blanc n'est pas disponible.";
        }
        string title = Text(root, "titre");
        if (title.Length == 0)
        {
            title = "Tableau";
        }

        if (root.ValueKind == JsonValueKind.Object &&
            root.TryGetProperty("elements", out JsonElement elementList) &&
            elementList.ValueKind == JsonValueKind.Array)
        {
            var elements = new List<BoardElement>();
            var known = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (JsonElement item in elementList.EnumerateArray())
            {
                if (elements.Count >= 60)
                {
                    break;
                }
                string id = Text(item, "id").Trim();
                string kind = Text(item, "type").Trim().ToLowerInvariant();
                if (id.Length == 0 || !known.Add(id))
                {
                    continue;
                }
                if (kind.Length == 0)
                {
                    kind = "texte";
                }
                string expression = Text(item, "expression");
                if (kind == "courbe")
                {
                    if (expression.Length == 0)
                    {
                        continue;
                    }
                    try
                    {
                        MathEval.Compile(expression);
                    }
                    catch (FormatException error)
                    {
                        return "Courbe refusée : " + error.Message + " (écrire par exemple x^2 - 3).";
                    }
                }

                var points = new List<BoardPoint>();
                if (item.TryGetProperty("points", out JsonElement vertices) &&
                    vertices.ValueKind == JsonValueKind.Array)
                {
                    foreach (JsonElement pair in vertices.EnumerateArray())
                    {
                        if (pair.ValueKind == JsonValueKind.Array && pair.GetArrayLength() >= 2)
                        {
                            points.Add(new BoardPoint(pair[0].GetDouble(), pair[1].GetDouble()));
                        }
                    }
                }

                double size = Double(item, "taille", 0);
                BoardElement element = new BoardElement
                {
                    Id = id,
                    Kind = kind,
                    X1 = Double(item, "x1", 0),
                    Y1 = Double(item, "y1", 0),
                    X2 = Double(item, "x2", 0),
                    Y2 = Double(item, "y2", 0),
                    X3 = Double(item, "x3", 0),
                    Y3 = Double(item, "y3", 0),
                    Radius = Double(item, "r", 60),
                    Points = points,
                    Text = Text(item, "texte"),
                    Label = Text(item, "label"),
                    Source = Text(item, "src"),
                    Credit = Text(item, "credit"),
                    Color = Text(item, "couleur"),
                    Filled = Flag(item, "rempli"),
                    Dashed = Flag(item, "pointille"),
                    Width = Double(item, "epaisseur", size > 0 ? size : 2.6),
                    Expression = expression,
                    From = Double(item, "de", -5),
                    To = Double(item, "a", 5),
                };
                if (kind == "carre")
                {
                    element = SquareOnSegment(element);
                }
                elements.Add(element);
            }
            if (elements.Count == 0)
            {
                return "Tableau refusé : aucun élément lisible (il faut id et type).";
            }
            FitCanvas(elements);
            CenterAreaLabels(elements);
            LabelSquares(elements, title);

            var steps = new List<BoardStep>();
            if (root.TryGetProperty("etapes", out JsonElement stepList) &&
                stepList.ValueKind == JsonValueKind.Array)
            {
                foreach (JsonElement item in stepList.EnumerateArray())
                {
                    if (steps.Count >= 24)
                    {
                        break;
                    }
                    steps.Add(new BoardStep(
                        Text(item, "dit"),
                        Ids(item, "montre", known),
                        Ids(item, "efface", known),
                        Ids(item, "focus", known)));
                }
            }
            if (steps.Count == 0)
            {
                steps.Add(new BoardStep("", elements.Select(element => element.Id).ToList(), [], []));
            }

            // Un élément absent de toutes les étapes ne s'afficherait jamais : on
            // le rattache à la dernière, plutôt que de perdre une partie du dessin.
            var shown = steps.SelectMany(step => step.Show)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
            var missing = elements.Select(element => element.Id)
                .Where(id => !shown.Contains(id))
                .ToList();
            if (missing.Count > 0)
            {
                BoardStep last = steps[^1];
                steps[^1] = last with { Show = last.Show.Concat(missing).ToList() };
            }

            return Board.Show(new BoardScene(title, elements, steps));
        }

        // Ancien format : un titre, des lignes, des courbes.
        var lines = new List<BoardLine>();
        if (root.ValueKind == JsonValueKind.Object &&
            root.TryGetProperty("lignes", out JsonElement items) &&
            items.ValueKind == JsonValueKind.Array)
        {
            foreach (JsonElement item in items.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.String)
                {
                    continue;
                }
                string line = (item.GetString() ?? "").Trim();
                if (line.Length > 0)
                {
                    lines.Add(new BoardLine(line));
                }
            }
        }
        var curves = new List<BoardCurve>();
        if (root.ValueKind == JsonValueKind.Object &&
            root.TryGetProperty("fonctions", out JsonElement functions) &&
            functions.ValueKind == JsonValueKind.Array)
        {
            foreach (JsonElement function in functions.EnumerateArray())
            {
                string expression = Text(function, "expression");
                if (expression.Length == 0)
                {
                    continue;
                }
                try
                {
                    MathEval.Compile(expression);
                }
                catch (FormatException error)
                {
                    return "Fonction refusée : " + error.Message + " (écrire par exemple x^2 - 3).";
                }
                curves.Add(new BoardCurve(expression, Double(function, "de", -5),
                    Double(function, "a", 5)));
            }
        }
        return Board.Show(BoardScene.FromScript(new BoardScript(title, lines, curves)));
    }

    /// <summary>
    /// Les libellés d'aires (a^2, b^2, c^2) sont souvent posés au hasard par le
    /// modèle et se chevauchent. On les recale au centre du carré le plus proche.
    /// </summary>
    private static void CenterAreaLabels(List<BoardElement> elements)
    {
        List<BoardElement> squares = elements
            .Where(element => element.Kind == "carre" && element.Points.Count >= 4)
            .ToList();
        if (squares.Count == 0)
        {
            return;
        }
        for (int index = 0; index < elements.Count; index++)
        {
            BoardElement text = elements[index];
            if (text.Kind != "texte" || !IsAreaLabel(text.Text))
            {
                continue;
            }
            BoardElement square = squares.MinBy(candidate =>
            {
                double cx = candidate.Points.Average(point => point.X);
                double cy = candidate.Points.Average(point => point.Y);
                return (text.X1 - cx) * (text.X1 - cx) + (text.Y1 - cy) * (text.Y1 - cy);
            })!;
            double size = text.Width > 4 ? text.Width : 22;
            elements[index] = text with
            {
                X1 = square.Points.Average(point => point.X) - size * 0.55,
                Y1 = square.Points.Average(point => point.Y) - size * 0.55,
            };
        }
    }

    /// <summary>
    /// Si le modèle oublie les libellés des trois carrés de Pythagore, on les
    /// ajoute nous-mêmes : le plus grand carré est celui de l'hypoténuse (c²),
    /// les deux autres sont a² et b². Le rendu les centre dans chaque carré.
    /// </summary>
    private static void LabelSquares(List<BoardElement> elements, string title)
    {
        bool pythagoras = title.Contains("pythagore", StringComparison.OrdinalIgnoreCase) ||
            elements.Any(element => element.Id.StartsWith("carre_", StringComparison.OrdinalIgnoreCase));
        if (!pythagoras || elements.Any(element =>
                element.Kind == "texte" && IsAreaLabel(element.Text)))
        {
            return;
        }
        var squares = elements
            .Select((element, index) => (element, index))
            .Where(item => item.element.Kind == "carre" && item.element.Points.Count >= 4)
            .ToList();
        if (squares.Count != 3 || squares.Any(item => item.element.Label.Length > 0))
        {
            return;
        }
        // Le nom du carré porte souvent l'intention du modèle (carre_a,
        // carre_ab…). On le suit ; sinon on retombe sur la taille : le plus
        // grand carré est celui de l'hypoténuse.
        string[] labels = ["a^2", "b^2", "c^2"];
        var named = squares
            .Select(item => LabelFor(item.element))
            .ToList();
        if (named.Any(label => label.Length == 0) ||
            named.Distinct(StringComparer.Ordinal).Count() != 3)
        {
            var ordered = squares.OrderBy(item => SideLength(item.element)).ToList();
            for (int rank = 0; rank < ordered.Count; rank++)
            {
                elements[ordered[rank].index] = ordered[rank].element with { Label = labels[rank] };
            }
            return;
        }
        for (int rank = 0; rank < squares.Count; rank++)
        {
            elements[squares[rank].index] = squares[rank].element with { Label = named[rank] };
        }
    }

    /// <summary>a² sur carre_a ou carre_ab, b² sur carre_b ou carre_ac, c² sinon.</summary>
    private static string LabelFor(BoardElement square)
    {
        string id = square.Id.ToLowerInvariant();
        if (id.EndsWith("_a", StringComparison.Ordinal) || id.EndsWith("ab", StringComparison.Ordinal))
        {
            return "a^2";
        }
        if (id.EndsWith("_b", StringComparison.Ordinal) || id.EndsWith("ac", StringComparison.Ordinal))
        {
            return "b^2";
        }
        if (id.EndsWith("_c", StringComparison.Ordinal) || id.EndsWith("bc", StringComparison.Ordinal))
        {
            return "c^2";
        }
        return "";
    }

    private static double SideLength(BoardElement square)
    {
        BoardPoint a = square.Points[0];
        BoardPoint b = square.Points[1];
        return Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));
    }

    /// <summary>« a2 », « a^2 » ou « a² » : un libellé d'aire, pas un mot.</summary>
    private static bool IsAreaLabel(string value)
    {
        string text = value.Replace(" ", "").Replace("²", "2").Replace("^", "");
        return text.Length == 2 && char.IsLetter(text[0]) && text[1] == '2';
    }

    /// <summary>
    /// Construit un carré sur le segment A-B, du côté opposé au point P. C'est
    /// ce qui manquait au carré de l'hypoténuse : le modèle donnait quatre
    /// sommets approximatifs et le carré tombait à côté du côté. Ici le carré
    /// est calculé, donc toujours collé au segment et tourné vers l'extérieur.
    /// </summary>
    private static BoardElement SquareOnSegment(BoardElement source)
    {
        double ax = source.X1, ay = source.Y1;
        double bx = source.X2, by = source.Y2;
        double dx = bx - ax, dy = by - ay;
        double length = Math.Sqrt(dx * dx + dy * dy);
        if (!double.IsFinite(length) || length < 1)
        {
            return source;
        }
        // Normale au segment, puis choix du côté : le carré doit s'éloigner de P.
        // Si P est du côté de la normale, on prend l'autre côté (produit scalaire).
        double nx = -dy / length, ny = dx / length;
        double mx = (ax + bx) / 2, my = (ay + by) / 2;
        if ((source.X3 - mx) * nx + (source.Y3 - my) * ny > 0)
        {
            nx = -nx;
            ny = -ny;
        }
        double ox = nx * length, oy = ny * length;
        return source with
        {
            Kind = "carre",
            Points = new List<BoardPoint>
            {
                new(ax, ay),
                new(bx, by),
                new(bx + ox, by + oy),
                new(ax + ox, ay + oy),
            },
        };
    }

    private static bool Flag(JsonElement item, string name) =>
        item.ValueKind == JsonValueKind.Object && item.TryGetProperty(name, out JsonElement value) &&
        value.ValueKind == JsonValueKind.True;

    private static IReadOnlyList<string> Ids(JsonElement item, string name, HashSet<string> known)
    {
        var list = new List<string>();
        if (item.ValueKind != JsonValueKind.Object ||
            !item.TryGetProperty(name, out JsonElement array) ||
            array.ValueKind != JsonValueKind.Array)
        {
            return list;
        }
        foreach (JsonElement value in array.EnumerateArray())
        {
            if (value.ValueKind != JsonValueKind.String)
            {
                continue;
            }
            string id = (value.GetString() ?? "").Trim();
            if (id.Length > 0 && known.Contains(id) &&
                !list.Contains(id, StringComparer.OrdinalIgnoreCase))
            {
                list.Add(id);
            }
        }
        return list;
    }

    private async Task<string> ScheduleAsync(string date, CancellationToken token)
    {
        DateTime day = DateTime.TryParse(date, out DateTime parsed) ? parsed.Date : DateTime.Today;
        IReadOnlyList<EntDay> week = await ent.WeekAsync(day, token: token);
        var text = new StringBuilder();
        text.AppendLine($"Emploi du temps de la semaine du {day:dd/MM/yyyy} :");
        foreach (EntDay item in week)
        {
            text.Append("- " + item.Date.ToString("dddd dd/MM") + " : ");
            var lessons = item.Lessons.Select(lesson =>
                (lesson.Start is null ? "" : lesson.Start.Value.ToString("HH:mm") + " ") +
                lesson.Subject +
                (lesson.Room.Length > 0 ? " (" + lesson.Room + ")" : "") +
                (lesson.Canceled ? " [annulé]" : "")).ToArray();
            text.AppendLine(lessons.Length == 0 ? "aucun cours" : string.Join(" | ", lessons));
        }
        return Limit(text.ToString());
    }

    private async Task<string> HomeworkAsync(int days, CancellationToken token)
    {
        IReadOnlyList<EntHomework> work = await ent.HomeworkAsync(Math.Clamp(days, 1, 60), token: token);
        var text = new StringBuilder();
        text.AppendLine($"Devoirs de l'ENT ({work.Count}) :");
        foreach (EntHomework item in work)
        {
            string due = item.Due is null ? "sans date" : item.Due.Value.ToString("ddd dd/MM");
            string detail = System.Text.RegularExpressions.Regex
                .Replace(item.Text, @"https?://\S+", "").Trim();
            text.AppendLine($"- {due} — {item.Subject} : {item.Title}" +
                            (detail.Length > 0 ? " (" + detail[..Math.Min(detail.Length, 200)] + ")" : ""));
        }
        return Limit(text.ToString());
    }

    /// <summary>
    /// « J'ai fait le devoir de maths » : on retrouve le devoir par identifiant,
    /// titre ou matière, puis on coche la case dans Mon Bureau Numérique.
    /// </summary>
    private async Task<string> MarkHomeworkAsync(string query, bool done, CancellationToken token)
    {
        if (string.IsNullOrWhiteSpace(query))
        {
            return "Précise le devoir : son titre ou sa matière.";
        }

        IReadOnlyList<EntHomework> items = await ent.HomeworkAsync(60, force: true, token: token);
        if (items.Count == 0)
        {
            return "Le cahier de textes de l'ENT est vide : il n'y a aucun devoir à cocher.";
        }

        EntHomework? match = MatchHomework(items, query);

        if (match is null)
        {
            string list = string.Join(" · ", items.Take(6)
                .Select(item => $"{item.Subject} — {item.Title}"));
            return $"Je ne trouve pas « {query} » dans le cahier de textes. Devoirs en cours : {list}.";
        }

        await ent.SetHomeworkDoneAsync(match.Id, done, token);
        return $"C'est noté dans Mon Bureau Numérique : « {match.Title} » ({match.Subject}) est " +
               (done ? "marqué fait." : "remis à faire.");
    }

    /// <summary>
    /// Retrouve le devoir dont parle l'élève. « maths » doit trouver
    /// « Mathématiques », « histoire geo » « Histoire-Géographie » : on compare
    /// des racines de mots (4 lettres) plutôt que des chaînes entières.
    /// Priorité au titre exact, puis à la matière, puis au meilleur recouvrement.
    /// </summary>
    public static EntHomework? MatchHomework(IReadOnlyList<EntHomework> items, string query)
    {
        if (items.Count == 0 || string.IsNullOrWhiteSpace(query))
        {
            return null;
        }

        string needle = Fold(query);
        EntHomework? exact = items.FirstOrDefault(item => item.Id == query)
            ?? items.FirstOrDefault(item => Fold(item.Title) == needle)
            ?? items.FirstOrDefault(item => Fold(item.Subject).Equals(needle, StringComparison.Ordinal))
            // « pc » ne doit pas s'arrêter sur « Apporter les PC » : une
            // recherche par sous-chaîne n'est fiable qu'à partir de 4 lettres.
            ?? (needle.Length >= 4
                ? items.FirstOrDefault(item =>
                    Fold(item.Title).Contains(needle, StringComparison.Ordinal))
                : null);
        if (exact is not null)
        {
            return exact;
        }

        HashSet<string> wanted = Stems(query);
        if (wanted.Count == 0)
        {
            return null;
        }

        return items
            .Select(item => (Item: item, Score: ScoreHomework(item, wanted)))
            .Where(candidate => candidate.Score > 0)
            .OrderByDescending(candidate => candidate.Score)
            .ThenBy(candidate => candidate.Item.Due ?? DateTimeOffset.MaxValue)
            .Select(candidate => candidate.Item)
            .FirstOrDefault();
    }

    private static int ScoreHomework(EntHomework item, HashSet<string> wanted)
    {
        HashSet<string> subject = Stems(item.Subject);
        HashSet<string> title = Stems(item.Title);
        int score = 0;

        // « svt » doit trouver « Sciences Vie & Terre », « pc » « Physique-Chimie » :
        // les sigles sont les initiales des mots de la matière.
        string initials = Initials(item.Subject);
        if (initials.Length >= 2 && wanted.Contains(initials))
        {
            score += 6;
        }

        foreach (string stem in wanted)
        {
            // La matière pèse plus lourd que le titre : « maths » désigne la
            // matière même si le titre parle d'exercices.
            if (subject.Contains(stem))
            {
                score += 4;
            }
            else if (title.Contains(stem))
            {
                score += 2;
            }
        }
        return score;
    }

    /// <summary>Sigle d'une matière : « Sciences Vie & Terre » → « svt ».</summary>
    private static string Initials(string text)
    {
        var letters = new StringBuilder();
        foreach (string word in Fold(text).Split(
                     [' ', '-', '_', '&', '\'', '’', '.', ',', '/', '(', ')'],
                     StringSplitOptions.RemoveEmptyEntries))
        {
            if (word is "de" or "du" or "des" or "la" or "le" or "les" or "et" or "a")
            {
                continue;
            }
            if (char.IsLetterOrDigit(word[0]))
            {
                letters.Append(word[0]);
            }
        }
        return letters.ToString();
    }

    /// <summary>Racines des mots utiles : « mathématiques » et « maths » → « math ».</summary>
    private static HashSet<string> Stems(string text)
    {
        string[] stop =
        [
            "le", "la", "les", "de", "des", "du", "un", "une", "mon", "ma", "mes",
            "pour", "sur", "en", "et", "au", "aux", "dans", "avec", "ce", "cette",
            "fait", "faire", "devoir", "devoirs", "exercice", "exercices", "cours",
            "lecon", "rendre", "rendu", "est", "ai", "j", "il", "elle", "a", "as",
        ];
        var stems = new HashSet<string>(StringComparer.Ordinal);
        foreach (string word in Fold(text).Split(
                     [' ', '-', '_', '\'', '’', '.', ',', ':', ';', '!', '?', '(', ')', '/'],
                     StringSplitOptions.RemoveEmptyEntries))
        {
            if (word.Length < 2 || stop.Contains(word))
            {
                continue;
            }
            stems.Add(word.Length <= 4 ? word : word[..4]);
        }
        return stems;
    }

    /// <summary>Comparaison sans casse ni accents : « theorie » trouve « Théorie ».</summary>
    private static string Fold(string text)
    {
        string plain = (text ?? "").Trim().ToLowerInvariant();
        string folded = plain.Normalize(System.Text.NormalizationForm.FormD);
        var clean = new StringBuilder(folded.Length);
        foreach (char letter in folded)
        {
            if (System.Globalization.CharUnicodeInfo.GetUnicodeCategory(letter) !=
                System.Globalization.UnicodeCategory.NonSpacingMark)
            {
                clean.Append(letter);
            }
        }
        return clean.ToString();
    }

    private async Task<string> MoodleTasksAsync(int days, CancellationToken token)
    {
        if (!moodle.Configured)
        {
            return "Aucun accès Moodle enregistré (Réglages → Moodle).";
        }
        IReadOnlyList<MoodleTask> tasks = await moodle.UpcomingAsync(Math.Clamp(days, 1, 60), token);
        var text = new StringBuilder();
        text.AppendLine($"Échéances Moodle ({tasks.Count}) :");
        foreach (MoodleTask task in tasks)
        {
            string due = task.Due is null ? "sans date" : task.Due.Value.ToString("ddd dd/MM HH:mm");
            text.AppendLine($"- {due} — {task.Course} : {task.Name}" +
                            (task.Kind.Length > 0 ? " [" + task.Kind + "]" : ""));
        }
        return Limit(text.ToString());
    }

    private async Task<string> MoodleCoursesAsync(CancellationToken token)
    {
        if (!moodle.Configured)
        {
            return "Aucun accès Moodle enregistré (Réglages → Moodle).";
        }
        IReadOnlyList<MoodleCourse> courses = await moodle.CoursesAsync(token);
        return Limit(courses.Count == 0
            ? "Aucun cours Moodle visible."
            : "Cours Moodle : " + string.Join(" · ", courses.Select(course => course.Name)));
    }

    private string SkillsText() => skills?.Describe() ??
        "Aucune compétence installée : le dossier skills de Jarvis est vide.";

    private string ReadSkill(string name) => skills is null
        ? "Les compétences ne sont pas chargées."
        : skills.Read(name);

    private string Notes(JsonElement args)
    {
        string query = Text(args, "recherche");
        if (query.Length == 0)
        {
            return "Précise les mots à chercher dans les notes.";
        }
        string found = brain.Recall(query);
        return found.Length == 0 ? "Rien trouvé dans les notes pour « " + query + " »." : Limit(found);
    }

    private static string Text(JsonElement root, string name) =>
        root.ValueKind == JsonValueKind.Object && root.TryGetProperty(name, out JsonElement value) &&
        value.ValueKind == JsonValueKind.String
            ? (value.GetString() ?? "").Trim()
            : "";

    private static double Double(JsonElement root, string name, double fallback) =>
        root.ValueKind == JsonValueKind.Object && root.TryGetProperty(name, out JsonElement value) &&
        value.ValueKind == JsonValueKind.Number && value.TryGetDouble(out double number)
            ? number
            : fallback;

    private static bool Bool(JsonElement root, string name, bool fallback) =>
        root.ValueKind == JsonValueKind.Object && root.TryGetProperty(name, out JsonElement value)
            ? value.ValueKind switch
            {
                JsonValueKind.True => true,
                JsonValueKind.False => false,
                _ => fallback,
            }
            : fallback;

    private static int Number(JsonElement root, string name, int fallback) =>
        root.ValueKind == JsonValueKind.Object && root.TryGetProperty(name, out JsonElement value) &&
        value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out int number)
            ? number
            : fallback;

    private static string Limit(string text) => text.Length <= 3500 ? text : text[..3499] + "…";
}
