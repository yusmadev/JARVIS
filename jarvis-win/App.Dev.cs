using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using Jarvis.Core;
using Jarvis.Core.Ent;
using Jarvis.Ui;
using NAudio.Wave;

namespace Jarvis;

/// <summary>
/// Vérifications de développement, lancées par une option de ligne de commande
/// (<c>Jarvis.exe --ent-check rapport.txt</c>, <c>--board-check</c>, …).
/// Rien ici n'est appelé pendant l'usage normal de Jarvis : ces méthodes
/// écrivent un rapport lisible dans un fichier, puis ferment l'application.
/// </summary>
public partial class App
{
	private Dictionary<string, (int Arity, Action<string[]> Run)>? _devCommands;

	/// <summary>
	/// La table des options de vérification, construite au premier appel : chaque
	/// entrée associe une option, le nombre d'arguments qu'elle exige après elle,
	/// et le travail à faire.
	/// </summary>
	private Dictionary<string, (int Arity, Action<string[]> Run)> DevCommands =>
		_devCommands ??= BuildDevCommands();

	/// <summary>
	/// Reconnaît une option de vérification et l'exécute. Renvoie <c>true</c> quand
	/// l'option a été prise en charge : l'application ne démarre alors pas.
	/// </summary>
	internal bool TryRunDevCommand(string[] args)
	{
		if (args.Length == 0)
		{
			return false;
		}
		// --aura-live ne remplace pas le démarrage : il décrit seulement la scène.
		if (args[0] == "--aura-live" && args.Length >= 2)
		{
			_auraLive = args[1];
			return false;
		}
		if (!DevCommands.TryGetValue(args[0], out var command) || args.Length <= command.Arity)
		{
			return false;
		}
		_snapshotMode = true;
		command.Run(args);
		return true;
	}

	/// <summary>
	/// Une entrée par option. Les vérifications qui écrivent un fichier puis
	/// ferment l'application restent telles quelles ; les autres continuent dans
	/// le code de démarrage normal.
	/// </summary>
	private Dictionary<string, (int Arity, Action<string[]> Run)> BuildDevCommands()
	{
		Dictionary<string, (int Arity, Action<string[]> Run)> commands = new(StringComparer.Ordinal);

		void Command(string name, int arity, Action<string[]> run) => commands[name] = (arity, run);

		Command("--snapshot", 1, args => Snapshot(args[1]));
		Command("--icon", 1, args => RunIcon(args[1], args.Length > 2 ? int.Parse(args[2]) : 256));
		Command("--motion-check", 1, args => RunMotionCheck(args[1]));
		Command("--ent-search", 2, args => RunEntSearchAsync(args[1], args[2]));
		Command("--ent-check", 1, args => RunEntCheckAsync(args[1]));
		Command("--voice-render", 2, args => RunVoiceRenderAsync(args[1], args[2]));
		Command("--kokoro-check", 1, args => RunKokoroCheckAsync(args[1]));
		Command("--computer-check", 3, args => RunComputerCheckAsync(args[1], args[2], args[3]));
		Command("--ui-test", 1, args => RunUiTestAsync(args[1]));
		Command("--llm-check", 1, args => RunLlmCheckAsync(args[1]));
		Command("--skills-check", 2, args => RunSkillsCheck(args[1], args[2]));
		Command("--mcp-check", 1, args => RunMcpCheckAsync(args[1]));
		Command("--tools-check", 2, args => RunToolsCheckAsync(args[1], args[2]));
		Command("--brain-sync", 1, args => RunBrainSyncAsync(args[1]));
		Command("--brain-recall", 2, args => RunBrainRecall(args[1], args[2]));
		Command("--tool-probe", 1, args => RunToolProbeAsync(args[1], string.Join(' ', args.Skip(2))));
		Command("--chat-check", 1, args => RunChatCheckAsync(args[1]));
		Command("--resilience-check", 1, args => RunResilienceCheckAsync(args[1]));
		Command("--aura-check", 1, args => RunAuraCheckAsync(args[1]));
		Command("--board-check", 1, args => RunBoardCheckAsync(args[1]));
		Command("--board-json", 2, args => RunBoardJsonAsync(args[1], args[2]));
		// Vraie conversation, vrai prompt, vrais outils : la scène est capturée
		// pour vérifier ce que le modèle dessine réellement.
		Command("--board-chat-check", 2, args => RunBoardChatCheckAsync(args[1], string.Join(' ', args.Skip(2))));
		Command("--template-check", 2, args => RunTemplateCheckAsync(args[1], args[2]));
		Command("--share-check", 1, args => RunShareCheckAsync(args[1]));
		Command("--export-check", 1, args => RunExportCheckAsync(args[1]));
		Command("--homework-match-check", 2, args => RunHomeworkMatchCheckAsync(args[1], string.Join(' ', args.Skip(2))));
		Command("--homework-write-check", 1, args => RunHomeworkWriteCheckAsync(args[1]));
		Command("--edge-render", 2, args => RunEdgeRenderAsync(args[1], args[2]));
		Command("--moodle-check", 1, args => RunMoodleCheckAsync(args[1]));
		Command("--school-brief", 2, args => RunSchoolBriefAsync(args[1], args[2]));
		Command("--wake-probe", 2, args => RunWakeProbe(args[1], args[2]));

		// Celles-ci tiennent en quelques lignes : inutile de les déplacer.
		Command("--edge-token", 1, args =>
		{
			string token = EdgeToken.Generate(double.Parse(args[1], CultureInfo.InvariantCulture));
			File.WriteAllText(Target(args, "edge-token.txt"), token + "\n");
			Application.Current.Shutdown();
		});
		Command("--speech-check", 1, args =>
		{
			File.WriteAllText(Target(args, "speech-check.txt"), TextClean.ToSpeech(args[1]) + "\n");
			Application.Current.Shutdown();
		});
		Command("--md-bench", 1, args =>
		{
			File.WriteAllText(args[1], MarkdownBench.Run() + "\n");
			Application.Current.Shutdown();
		});
		Command("--ocr", 2, args =>
		{
			Task.Run(async () =>
			{
				try
				{
					string text = await new WindowsCourseOcr().ReadAsync(args[1]);
					File.WriteAllText(args[2], text + "\n");
				}
				catch (Exception ex)
				{
					File.WriteAllText(args[2], "ERREUR : " + ex.Message + "\n");
				}
				Application.Current.Dispatcher.Invoke(() => Application.Current.Shutdown());
			});
		});
		Command("--wake-threshold-check", 1, args =>
		{
			Directory.CreateDirectory(AppConfig.Folder);
			File.WriteAllText(AppConfig.FilePath, "{ \"wake\": { \"enabled\": false, \"threshold\": 0.5 } }");
			AppConfig config = AppConfig.Load();
			File.WriteAllText(args[1], $"seuil lu : {config.Wake.Threshold:0.00}, version {config.Wake.ThresholdVersion}\n");
			Application.Current.Shutdown();
		});
		Command("--oauth-check", 1, args =>
		{
			string challenge = OpenRouterAuth.Challenge("dBjftJeZ4CVP-mB92K27uhbUJU1p1r_wW1gFWFOEjXk");
			string verdict = challenge == "E9Melhoa2OwvFrEMTJguCHaoeK1t8URWbuGJSstw-cM" ? "conforme RFC 7636" : "ÉCART";
			File.WriteAllText(args[1],
				$"PKCE : {verdict} ({challenge})\nURL : " +
				OpenRouterAuth.AuthorizationUrl("http://127.0.0.1:9999/callback", challenge) + "\n");
			Application.Current.Shutdown();
		});
		Command("--wake-selfcheck", 1, args =>
		{
			File.WriteAllText(args[1], WakeWord.SelfCheck() + "\n");
			Application.Current.Shutdown();
		});
		Command("--math-check", 1, args =>
		{
			File.WriteAllText(args[1], MathCheck.Run());
			Application.Current.Shutdown();
		});
		Command("--scroll-check", 1, args =>
		{
			// Ce que la souris peut renvoyer en survolant du texte : des nœuds de
			// contenu, qui ne sont pas des objets visuels.
			Run run = new Run("texte");
			TextBlock block = new TextBlock();
			block.Inlines.Add(run);
			Hyperlink link = new Hyperlink(new Run("lien"));
			Paragraph paragraph = new Paragraph(new Run("paragraphe"));
			var report = new StringBuilder();
			report.AppendLine("Run : " + Jarvis.Ui.SmoothScroll.Probe(run));
			report.AppendLine("Hyperlink : " + Jarvis.Ui.SmoothScroll.Probe(link));
			report.AppendLine("Paragraph : " + Jarvis.Ui.SmoothScroll.Probe(paragraph));
			report.AppendLine("TextBlock : " + Jarvis.Ui.SmoothScroll.Probe(block));
			report.AppendLine("source nulle : " + Jarvis.Ui.SmoothScroll.Probe(null));
			File.WriteAllText(args[1], report.ToString());
			Application.Current.Shutdown();
		});
		Command("--config-check", 1, args =>
		{
			AppConfig probe = AppConfig.Load();
			File.WriteAllText(args[1],
				$"fichier : {AppConfig.FilePath}\narchive : {probe.HomeworkArchive.Count}\n" +
				$"nom : {probe.StudentName}\ndevoirs cochés : {probe.HomeworkDone.Count}\n");
			Application.Current.Shutdown();
		});
		Command("--board-gate", 2, args =>
		{
			// Vérifie la porte du tableau sans appeler aucun modèle.
			string phrase = string.Join(' ', args.Skip(2));
			File.WriteAllText(args[1],
				$"« {phrase} » → tableau {ChatService.WantsBoard(phrase)}\n");
			Application.Current.Shutdown();
		});
		Command("--ent-login", 0, _ =>
		{
			EntAuth auth = new EntAuth(AppConfig.Load(), new SecretStore());
			new LoginWindow(new EntLoginFlow(auth)).Show();
		});

		return commands;
	}

	/// <summary>Le fichier demandé, ou le nom par défaut quand il est omis.</summary>
	private static string Target(string[] args, string fallback) => args.Length >= 3 ? args[2] : fallback;

	private async void RunEntCheckAsync(string path)
	{
		StringBuilder report = new StringBuilder();
		report.AppendLine($"Jarvis — contrôle ENT du {DateTime.Now:dd/MM/yyyy à HH:mm}");
		try
		{
			AppConfig config = AppConfig.Load();
			EntService service = new EntService(config, new SecretStore());
			if (!service.Connected)
			{
				report.AppendLine("Aucun jeton ENT : connecte-toi d'abord dans les réglages de Jarvis.");
			}
			else
			{
				EntProfile profile = await service.EnsureProfileAsync();
				report.AppendLine($"Profil : {profile.DisplayName} · {profile.ClassName} · {profile.SchoolName}");
				report.AppendLine($"Identifiant élève : {profile.StudentId} · établissement : {config.Ent.SchoolId}");
				IReadOnlyList<EntDay> days = await service.WeekAsync(DateTime.Today, force: true);
				report.AppendLine($"Agenda : {days.Count} jour(s), {days.Sum((EntDay entDay) => entDay.Lessons.Count)} cours");
				foreach (EntDay day in days)
				{
					string lessons = ((day.Lessons.Count == 0) ? "—" : string.Join(" | ", day.Lessons.Select((EntLesson lesson) => $"{lesson.Start:HH:mm} {lesson.Subject}" + (lesson.Canceled ? " (annulé)" : ""))));
					report.AppendLine($"  {day.Date:ddd dd/MM} : {lessons}");
				}
				IReadOnlyList<EntHomework> homework = await service.HomeworkAsync(21, force: true);
				report.AppendLine($"Cahier de textes : {homework.Count} devoir(s) à venir");
				foreach (EntHomework item in homework)
				{
					report.AppendLine($"  [{item.Due:ddd dd/MM}] {item.Subject} — {item.Title} ({item.Text.Length} car.)");
				}
			}
		}
		catch (Exception ex)
		{
			report.AppendLine("Erreur : " + ex.Message);
		}
		try
		{
			File.WriteAllText(path, report.ToString());
		}
		catch (Exception ex) when ((ex is IOException || ex is UnauthorizedAccessException) ? true : false)
		{
		}
		Application.Current.Shutdown();
	}

	private async void RunVoiceRenderAsync(string text, string path)
	{
		string report;
		try
		{
			AppConfig config = AppConfig.Load();
			byte[] wav = await SystemVoices.RenderAsync(text, config.Voice.VoiceName, config.Voice.Rate);
			File.WriteAllBytes(path, wav);
			SystemVoice? voice = SystemVoices.Pick(config.Voice.VoiceName);
			report = $"voix : {voice?.Label ?? "aucune"}\noctets : {wav.Length}\n";
		}
		catch (Exception ex)
		{
			report = "Erreur : " + ex.Message;
		}
		Finish(path, report);
	}

	private async void RunEdgeRenderAsync(string text, string path)
	{
		string report;
		try
		{
			byte[] audio = await EdgeTts.RenderAsync(text, "fr-FR-DeniseNeural", 0);
			File.WriteAllBytes(path, audio);
			report = $"voix : Denise\noctets : {audio.Length}\n";
		}
		catch (Exception ex)
		{
			report = "Erreur : " + ex.Message + "\n\n" + EdgeTts.LastRequest;
		}
		Finish(path, report);
	}

	/// <summary>
	/// Les contrôles de voix écrivent un WAV, puis leur rapport à côté, et
	/// ferment : seule la synthèse change de l'un à l'autre.
	/// </summary>
	private static void Finish(string path, string report)
	{
		try
		{
			File.WriteAllText(path + ".txt", report);
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
		{
		}
		Application.Current.Shutdown();
	}

	/// <summary>
	/// La voix locale, sans passer par la fenêtre : dit si le modèle et le
	/// fichier de voix sont là, puis écrit un vrai WAV. C'est le contrôle qui
	/// manquait quand Kokoro retombait en silence sur la voix Windows.
	/// </summary>
	private async void RunKokoroCheckAsync(string path)
	{
		var report = new StringBuilder();
		try
		{
			report.AppendLine("modèle : " + (KokoroTts.Installed ? "présent" : "absent"));
			report.AppendLine("voix : " + (File.Exists(KokoroTts.VoicePath) ? KokoroTts.VoicePath : "absente"));
			string wav = await KokoroTts.RenderFileAsync(
				"Bonjour, je suis Jarvis. Ceci est un essai de la voix locale.");
			File.Copy(wav, path, overwrite: true);
			long size = new FileInfo(path).Length;
			report.AppendLine("fichier : " + size + " octets");
			report.AppendLine(size > 44000 ? "OK" : "ÉCHEC : audio vide");
		}
		catch (Exception ex)
		{
			report.AppendLine("échec : " + ex.GetType().Name + " — " + ex.Message);
		}
		Finish(path, report.ToString());
	}

	private async void RunComputerCheckAsync(string tool, string arguments, string path)
	{
		string report;
		try
		{
			AppConfig config = AppConfig.Load();
			if (tool.StartsWith("off:", StringComparison.Ordinal))
			{
				tool = tool.Substring(4);
				config.Control.Enabled = false;
			}
			SecretStore secrets = new SecretStore();
			EntService ent = new EntService(config, secrets);
			MoodleClient moodle = new MoodleClient(config, secrets);
			Brain brain = new Brain(ent, moodle);
			ToolBox tools = new ToolBox(ent, moodle, brain, config);
			report = await tools.RunAsync(tool, arguments);
		}
		catch (Exception ex)
		{
			report = "Erreur : " + ex.Message;
		}
		File.WriteAllText(path, report);
		Application.Current.Shutdown();
	}

	private async void RunUiTestAsync(string path)
	{
		StringBuilder report = new StringBuilder();
		HashSet<int> before = new HashSet<int>(from p in Process.GetProcessesByName("notepad")
			select p.Id);
		Process? launched = null;
		try
		{
			string testFile = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "jarvis-ui-test.txt");
			File.WriteAllText(testFile, "");
			launched = Process.Start(new ProcessStartInfo("notepad.exe", "\"" + testFile + "\"")
			{
				UseShellExecute = true
			});
			nint handle = IntPtr.Zero;
			for (int attempt = 0; attempt < 40; attempt++)
			{
				if (handle != IntPtr.Zero)
				{
					break;
				}
				await Task.Delay(200);
				handle = ComputerTools.FindWindow("jarvis-ui-test");
			}
			if (handle == IntPtr.Zero)
			{
				report.AppendLine("ÉCHEC : fenêtre du Bloc-notes introuvable.");
			}
			else
			{
				ComputerTools.BringToFront(handle);
				await Task.Delay(500);
				var (x, y) = ComputerTools.Center(handle);
				report.AppendLine("Clic souris : " + ComputerTools.ClickAt(x, y, "gauche") + $" ({x},{y})");
				await Task.Delay(300);
				ComputerTools.Keys("ctrl+a");
				ComputerTools.Keys("suppr");
				string stamp = "Bonjour Jarvis " + DateTime.Now.ToString("HH:mm:ss");
				report.AppendLine("Frappe : " + ComputerTools.Type(stamp));
				await Task.Delay(400);
				ComputerTools.Keys("ctrl+a");
				ComputerTools.Keys("ctrl+c");
				await Task.Delay(500);
				string copied = (Clipboard.ContainsText() ? Clipboard.GetText().Trim() : "");
				report.AppendLine((copied == stamp) ? "VÉRIFIÉ : le texte tapé est bien dans le Bloc-notes." : ("ÉCHEC : le Bloc-notes contient « " + copied + " »."));
				ComputerTools.Keys("ctrl+s");
				await Task.Delay(800);
				string saved = (File.Exists(testFile) ? File.ReadAllText(testFile).Trim() : "");
				string focus = ComputerTools.ForegroundTitle();
				report.AppendLine("Après ctrl+s, fenêtre au premier plan : « " + focus + " »");
				if (saved != stamp && !focus.Contains("jarvis-ui-test", StringComparison.OrdinalIgnoreCase))
				{
					ComputerTools.Keys("entree");
					await Task.Delay(900);
					saved = (File.Exists(testFile) ? File.ReadAllText(testFile).Trim() : "");
					if (saved != stamp && ComputerTools.ForegroundTitle().Contains("remplac", StringComparison.OrdinalIgnoreCase))
					{
						ComputerTools.Keys("entree");
						await Task.Delay(900);
						saved = (File.Exists(testFile) ? File.ReadAllText(testFile).Trim() : "");
					}
				}
				report.AppendLine((saved == stamp) ? "VÉRIFIÉ : le texte a été enregistré par le Bloc-notes." : ("ÉCHEC : le fichier contient « " + saved + " »."));
				ComputerTools.BringToFront(handle);
				await Task.Delay(300);
				report.AppendLine("Clic par libellé : " + ComputerTools.Click("Fichier"));
				await Task.Delay(400);
				ComputerTools.Keys("echap");
			}
		}
		catch (Exception ex)
		{
			report.AppendLine("Erreur du test : " + ex.Message);
		}
		finally
		{
			Process[] processesByName = Process.GetProcessesByName("notepad");
			foreach (Process process in processesByName)
			{
				try
				{
					if (!before.Contains(process.Id) && process.MainWindowTitle.Contains("jarvis-ui-test"))
					{
						process.Kill();
					}
				}
				catch (Exception ex)
				{
				    Log.Error("erreur ignorée", ex);
				}
				process.Dispose();
			}
			launched?.Dispose();
		}
		File.WriteAllText(path, report.ToString());
		Application.Current.Shutdown();
	}

	private async void RunHomeworkMatchCheckAsync(string path, string query)
	{
		StringBuilder report = new StringBuilder();
		try
		{
			AppConfig config = AppConfig.Load();
			EntService ent = new EntService(config, new SecretStore());
			IReadOnlyList<EntHomework> items = await ent.HomeworkAsync(60, force: true);
			report.AppendLine("devoirs : " + items.Count);
			foreach (EntHomework item in items)
			{
				report.AppendLine($"- {item.Subject} — {item.Title} ({item.Id})");
			}
			EntHomework? match = ToolBox.MatchHomework(items, query);
			report.AppendLine(match is null
				? $"« {query} » → aucun rapprochement"
				: $"« {query} » → {match.Subject} — {match.Title} ({match.Id})");
		}
		catch (Exception ex)
		{
			report.AppendLine("échec : " + ex.Message);
		}
		File.WriteAllText(path, report.ToString());
		Application.Current.Shutdown();
	}

	private async void RunHomeworkWriteCheckAsync(string path)
	{
		StringBuilder report = new StringBuilder();
		try
		{
			AppConfig config = AppConfig.Load();
			EntService ent = new EntService(config, new SecretStore());
			IReadOnlyList<EntHomework> items = await ent.HomeworkAsync(60, force: true);
			report.AppendLine("devoirs lus : " + items.Count);
			if (items.Count == 0)
			{
				report.AppendLine("aucun devoir à tester : écriture non validée");
			}
			else
			{
				EntHomework first = items[0];
				report.AppendLine($"PATCH sans changement : {first.Subject} — {first.Title} ({first.Id})");
				await ent.SetHomeworkDoneAsync(first.Id, false);
				report.AppendLine("écriture acceptée : MBN autorise le marquage des devoirs");
			}
		}
		catch (Exception ex)
		{
			report.AppendLine("échec : " + ex.Message);
		}
		File.WriteAllText(path, report.ToString());
		Application.Current.Shutdown();
	}

	private async void RunToolProbeAsync(string path, string question)
	{
		StringBuilder report = new StringBuilder();
		report.AppendLine("question : " + question);
		report.AppendLine($"porte outils : école={SchoolContext.Wants(question)}, tableau={ChatService.WantsBoard(question)}");
		AppConfig config = AppConfig.Load();
		LlmClient client = new LlmClient(config, new SecretStore());
		try
		{
			ToolTurn turn = await client.ProposeToolsAsync(new[] { TurnMessage.Invite(question) }, "Tu es Jarvis, assistant scolaire. Utilise l'outil adapté quand la demande s'y prête.");
			report.AppendLine("fournisseur : " + ((turn.Provider.Length == 0) ? "aucun" : turn.Provider));
			report.AppendLine("outils demandés (auto) : " + ((turn.Calls.Count == 0) ? "aucun" : string.Join(", ", turn.Calls.Select((ToolCall toolCall) => toolCall.Name))));
			ToolTurn forced = await client.ProposeToolsAsync(new[] { TurnMessage.Invite(question) }, "Tu es Jarvis, assistant scolaire. Utilise l'outil adapté quand la demande s'y prête.", requireTool: true);
			report.AppendLine("outils demandés (imposé) : " + ((forced.Calls.Count == 0) ? "aucun" : string.Join(", ", forced.Calls.Select((ToolCall toolCall) => toolCall.Name))));
			report.AppendLine("réponse brute : " + client.LastToolRaw);
			foreach (ToolCall call in forced.Calls)
			{
				string arguments = ((call.Arguments.Length > 300) ? (call.Arguments.Substring(0, 297) + "…") : call.Arguments);
				report.AppendLine($"  {call.Name} {arguments}");
				if (call.Name == "tableau")
				{
					File.WriteAllText(path + ".json", call.Arguments);
				}
			}
		}
		catch (Exception ex)
		{
			report.AppendLine("échec : " + ex.Message);
		}
		File.WriteAllText(path, report.ToString());
		Shutdown();
	}

	private async void RunChatCheckAsync(string path)
	{
		StringBuilder report = new StringBuilder();
		AppConfig config = AppConfig.Load();
		LlmClient client = new LlmClient(config, new SecretStore());
		Stopwatch watch = Stopwatch.StartNew();
		try
		{
			string answer = await client.StreamAsync(new[] { TurnMessage.Invite("Dis simplement : bonjour") }, "Réponds en un seul mot.", null, (string _) =>
			{
			});
			report.AppendLine($"flux : {watch.ElapsedMilliseconds} ms · fournisseur {client.ProviderLabel}");
			report.AppendLine("réponse : " + answer.Trim());
		}
		catch (Exception ex)
		{
			report.AppendLine($"échec en {watch.ElapsedMilliseconds} ms : {ex.Message}");
		}
		report.AppendLine("état : " + string.Join(" · ", from status in LlmHealth.Snapshot(config.Llm.Order)
			select status.Label + (status.Ready ? " prêt" : $" pause {Math.Ceiling(status.Wait.TotalSeconds)} s")));
		File.WriteAllText(path, report.ToString());
		Shutdown();
	}

	private async void RunResilienceCheckAsync(string path)
	{
		StringBuilder report = new StringBuilder();
		LlmHealth.Fail("probe", "429 simulé", TimeSpan.FromSeconds(2L));
		report.AppendLine($"après échec : prêt={LlmHealth.Ready("probe")}, attente={LlmHealth.Wait("probe").TotalSeconds:0.0} s");
		await Task.Delay(2200);
		report.AppendLine($"après 2,2 s : prêt={LlmHealth.Ready("probe")}");
		LlmHealth.Ok("probe");
		report.AppendLine($"après succès : prêt={LlmHealth.Ready("probe")}");
		AppConfig config = AppConfig.Load();
		config.Llm.Order = new List<string>(1) { "ollama" };
		config.Llm.Models["ollama"] = "qwen2.5:0.5b";
		LlmClient client = new LlmClient(config, new SecretStore());
		Stopwatch watch = Stopwatch.StartNew();
		try
		{
			string answer = await client.CompleteAsync(new[] { new ChatMessage("user", "Bonjour") }, "Réponds en un mot.");
			report.AppendLine($"local : réponse en {watch.ElapsedMilliseconds} ms — « {answer} »");
		}
		catch (Exception ex)
		{
			report.AppendLine($"local absent : échec en {watch.ElapsedMilliseconds} ms — {ex.Message}");
		}
		File.WriteAllText(path, report.ToString());
		Shutdown();
	}

	private async void RunLlmCheckAsync(string path)
	{
		StringBuilder report = new StringBuilder();
		AppConfig config = AppConfig.Load();
		SecretStore secrets = new SecretStore();
		using HttpClient http = new HttpClient
		{
			Timeout = TimeSpan.FromSeconds(60L)
		};
		report.AppendLine($"Jarvis {typeof(App).Assembly.GetName().Version} — contrôle fournisseurs {DateTime.Now:dd/MM/yyyy HH:mm}");
		report.AppendLine("Clés : " + string.Join(", ", new string[3] { "groq", "openrouter", "unorouter" }.Select((string name) => name + (secrets.Has(name) ? " oui" : " non"))));
		string groq = secrets.Get("groq");
		if (groq.Length > 0)
		{
			report.AppendLine();
			report.AppendLine("Modèles Groq disponibles :");
			try
			{
				using HttpRequestMessage request = new HttpRequestMessage(HttpMethod.Get, "https://api.groq.com/openai/v1/models");
				request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", groq);
				using HttpResponseMessage response = await http.SendAsync(request);
				string body = await response.Content.ReadAsStringAsync();
				if (response.IsSuccessStatusCode)
				{
					using JsonDocument document = JsonDocument.Parse(body);
					foreach (JsonElement item in document.RootElement.GetProperty("data").EnumerateArray())
					{
						report.AppendLine("  " + item.GetProperty("id").GetString());
					}
				}
				else
				{
					report.AppendLine($"  HTTP {(int)response.StatusCode} {Head(body)}");
				}
			}
			catch (Exception ex)
			{
				report.AppendLine("  Erreur : " + ex.Message);
			}
		}
		string[] groqModels = new string[7]
		{
			config.Llm.Models.GetValueOrDefault("groq", ""),
			"openai/gpt-oss-120b",
			"openai/gpt-oss-20b",
			"llama-3.3-70b-versatile",
			"llama-3.1-8b-instant",
			"meta-llama/llama-4-scout-17b-16e-instruct",
			"qwen/qwen3-32b"
		};
		string[] openRouterModels = new string[5]
		{
			config.Llm.Models.GetValueOrDefault("openrouter", ""),
			"meta-llama/llama-3.3-70b-instruct:free",
			"nvidia/nemotron-3.5-lightning:free",
			"inclusionai/ling-3.2-flash:free",
			"nvidia/nemotron-3-nano-omni-30b-a3b-reasoning:free"
		};
		report.AppendLine();
		string[] unoRouterModels = new string[5]
		{
			config.Llm.Models.GetValueOrDefault("unorouter", ""),
			"gpt-oss-120b:free",
			"glm-4.7-flash:free",
			"qwen3.6-plus:free",
			"deepseek-r1:free"
		};
		report.AppendLine("Groq :");
		await ProbeModelsAsync(report, http, "https://api.groq.com/openai/v1/chat/completions", groq, groqModels);
		string openRouter = secrets.Get("openrouter");
		report.AppendLine();
		report.AppendLine("Groq — prompt réel de Jarvis, avec les outils :");
		int[] array = new int[3] { 400, 900, 2000 };
		foreach (int budget in array)
		{
			string text = $"  max_tokens {budget} : ";
			report.AppendLine(text + await ProbeJarvisAsync(http, "https://api.groq.com/openai/v1/chat/completions", groq, config.Llm.Models.GetValueOrDefault("groq", "openai/gpt-oss-120b"), budget));
		}
		report.AppendLine();
		report.AppendLine("OpenRouter :");
		await ProbeModelsAsync(report, http, "https://openrouter.ai/api/v1/chat/completions", openRouter, openRouterModels);
		string unoRouter = secrets.Get("unorouter");
		report.AppendLine();
		report.AppendLine("UnoRouter :");
		await ProbeModelsAsync(report, http, "https://api.unorouter.com/v1/chat/completions", unoRouter, unoRouterModels);
		File.WriteAllText(path, report.ToString());
		Application.Current.Shutdown();
	}

	private static async Task ProbeModelsAsync(StringBuilder report, HttpClient http, string url, string key, IEnumerable<string> models)
	{
		if (key.Length == 0)
		{
			report.AppendLine("  (aucune clé)");
			return;
		}
		foreach (string model in models.Where((string text) => text.Length > 0).Distinct())
		{
			report.AppendLine($"  {model}");
			report.AppendLine("    complet : " + await ProbeChatAsync(http, url, key, model, stream: false));
			report.AppendLine("    flux    : " + await ProbeChatAsync(http, url, key, model, stream: true));
		}
	}

	private static async Task<string> ProbeChatAsync(HttpClient http, string url, string key, string model, bool stream)
	{
		try
		{
			var payload = new
			{
				model = model,
				messages = new object[1]
				{
					new
					{
						role = "user",
						content = "Réponds seulement : bonjour"
					}
				},
				max_tokens = 300,
				stream = stream
			};
			using HttpRequestMessage request = new HttpRequestMessage(HttpMethod.Post, url);
			request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
			request.Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json");
			HttpResponseMessage httpResponseMessage = ((!stream) ? (await http.SendAsync(request)) : (await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead)));
			using HttpResponseMessage response = httpResponseMessage;
			if (!response.IsSuccessStatusCode)
			{
				object arg = (int)response.StatusCode;
				return $"HTTP {arg} {Head(await response.Content.ReadAsStringAsync())}";
			}
			if (!stream)
			{
				using (JsonDocument document = JsonDocument.Parse(await response.Content.ReadAsStringAsync()))
				{
					JsonElement choices = document.RootElement.GetProperty("choices");
					if (choices.GetArrayLength() != 0)
					{
						JsonElement message = choices[0].GetProperty("message");
						string content = ((message.TryGetProperty("content", out var text) && text.ValueKind == JsonValueKind.String) ? (text.GetString() ?? "") : "");
						string reason = ((message.TryGetProperty("reasoning", out var reasoning) && reasoning.ValueKind == JsonValueKind.String) ? $" · raisonnement {reasoning.GetString()?.Length ?? 0} car." : "");
						return $"{((content.Length == 0) ? "VIDE" : "ok ")} « {Head(content)} »{reason}";
					}
					return "aucun choix";
				}
			}
			string result;
			await using (Stream body2 = await response.Content.ReadAsStreamAsync())
			{
				using StreamReader reader = new StreamReader(body2);
				int contentChars = 0;
				int reasoningChars = 0;
				string finish = "";
				while (true)
				{
					string? line = await reader.ReadLineAsync();
					if (line == null)
					{
						break;
					}
					if (!line.StartsWith("data:", StringComparison.Ordinal))
					{
						continue;
					}
					string data = line.Substring(5).Trim();
					if (data.Length == 0 || data == "[DONE]")
					{
						continue;
					}
					try
					{
						JsonElement choices2;
						JsonElement finishElement;
						JsonElement delta;
						JsonElement text2;
						JsonElement reasoning2;
						using (JsonDocument document2 = JsonDocument.Parse(data))
						{
							if (!document2.RootElement.TryGetProperty("choices", out choices2) || choices2.GetArrayLength() == 0)
							{
								continue;
							}
							if (choices2[0].TryGetProperty("finish_reason", out finishElement) && finishElement.ValueKind == JsonValueKind.String)
							{
								finish = finishElement.GetString() ?? "";
							}
							if (!choices2[0].TryGetProperty("delta", out delta))
							{
								continue;
							}
							if (delta.TryGetProperty("content", out text2) && text2.ValueKind == JsonValueKind.String)
							{
								contentChars += text2.GetString()?.Length ?? 0;
							}
							if (delta.TryGetProperty("reasoning", out reasoning2) && reasoning2.ValueKind == JsonValueKind.String)
							{
								reasoningChars += reasoning2.GetString()?.Length ?? 0;
							}
						}
						choices2 = default;
						finishElement = default;
						delta = default;
						text2 = default;
						reasoning2 = default;
					}
					catch (JsonException)
					{
					}
				}
				result = ((contentChars == 0) ? "VIDE" : "ok") + $" {contentChars} car." + ((reasoningChars > 0) ? $" · raisonnement {reasoningChars} car." : "") + ((finish.Length > 0) ? (" · " + finish) : "");
			}
			return result;
		}
		catch (Exception ex)
		{
			return "Erreur : " + ex.Message;
		}
	}

	private static async Task<string> ProbeJarvisAsync(HttpClient http, string url, string key, string model, int budget)
	{
		try
		{
			using JsonDocument tools = JsonDocument.Parse(ToolBox.SchemaFor(computer: true));
			var payload = new
			{
				model = model,
				messages = new object[2]
				{
					new
					{
						role = "system",
						content = "Tu es Jarvis, l'assistant scolaire personnel d'un lycéen français.\r\nTu réponds en français, avec un ton direct, calme et chaleureux, comme un grand frère cultivé.\r\nTu expliques avec des mots simples et tu donnes l'essentiel d'abord, puis le détail utile.\r\nTu réponds en texte brut : pas de Markdown, pas d'astérisques, pas de titres, pas de tableaux.\r\nTu peux sauter une ligne pour séparer deux idées. Reste concis : cinq à huit phrases suffisent,\r\nsauf si l'élève demande un cours, un plan ou une explication longue.\r\nTu ne fais pas ses devoirs à sa place : tu l'aides à comprendre, tu vérifies son raisonnement.\r\nTu disposes d'outils pour lire les vraies données : emploi du temps, devoirs de l'ENT,\r\néchéances et cours Moodle, notes personnelles. Dès qu'une question dépend de ces données,\r\nappelle l'outil au lieu de dire que tu n'as pas accès, et n'invente jamais une date,\r\nune matière ou un devoir que l'outil n'a pas renvoyé.\r\nTu peux aussi agir sur l'ordinateur : lancer ou fermer une application, ouvrir, chercher,\r\nlire ou écrire un fichier (dans le dossier utilisateur), lire ou remplacer le presse-papiers,\r\nlister les fenêtres, faire une capture d'écran et lire le texte affiché, cliquer sur un bouton,\r\ntaper du texte, envoyer des touches, exécuter une commande, redémarrer ou éteindre.\r\nPour les actions destructrices, l'application affiche elle-même une confirmation.\r\nQuand c'est possible, clique sur le libellé visible plutôt qu'à des coordonnées."
					},
					new
					{
						role = "user",
						content = "Explique-moi la photosynthèse simplement"
					}
				},
				temperature = 0.4,
				max_tokens = budget,
				tools = tools.RootElement.Clone(),
				tool_choice = "auto",
				stream = true
			};
			using HttpRequestMessage request = new HttpRequestMessage(HttpMethod.Post, url);
			request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
			request.Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json");
			using HttpResponseMessage response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead);
			if (!response.IsSuccessStatusCode)
			{
				object arg = (int)response.StatusCode;
				return $"HTTP {arg} {Head(await response.Content.ReadAsStringAsync())}";
			}
			string result;
			await using (Stream body = await response.Content.ReadAsStreamAsync())
			{
				using StreamReader reader = new StreamReader(body);
				int contentChars = 0;
				int reasoningChars = 0;
				int toolsSeen = 0;
				string finish = "";
				while (true)
				{
					string? line = await reader.ReadLineAsync();
					if (line == null)
					{
						break;
					}
					if (!line.StartsWith("data:", StringComparison.Ordinal))
					{
						continue;
					}
					string data = line.Substring(5).Trim();
					if (data.Length == 0 || data == "[DONE]")
					{
						continue;
					}
					try
					{
						JsonElement choices;
						JsonElement finishElement;
						JsonElement delta;
						JsonElement text;
						JsonElement reasoning;
						JsonElement calls;
						using (JsonDocument document = JsonDocument.Parse(data))
						{
							if (!document.RootElement.TryGetProperty("choices", out choices) || choices.GetArrayLength() == 0)
							{
								continue;
							}
							if (choices[0].TryGetProperty("finish_reason", out finishElement) && finishElement.ValueKind == JsonValueKind.String)
							{
								finish = finishElement.GetString() ?? "";
							}
							if (!choices[0].TryGetProperty("delta", out delta))
							{
								continue;
							}
							if (delta.TryGetProperty("content", out text) && text.ValueKind == JsonValueKind.String)
							{
								contentChars += text.GetString()?.Length ?? 0;
							}
							if (delta.TryGetProperty("reasoning", out reasoning) && reasoning.ValueKind == JsonValueKind.String)
							{
								reasoningChars += reasoning.GetString()?.Length ?? 0;
							}
							if (delta.TryGetProperty("tool_calls", out calls) && calls.ValueKind == JsonValueKind.Array)
							{
								toolsSeen += calls.GetArrayLength();
							}
						}
						choices = default;
						finishElement = default;
						delta = default;
						text = default;
						reasoning = default;
						calls = default;
					}
					catch (JsonException)
					{
					}
				}
				result = ((contentChars == 0) ? "AUCUN TEXTE" : $"{contentChars} car.") + ((reasoningChars > 0) ? $" · raisonnement {reasoningChars} car." : "") + ((toolsSeen > 0) ? $" · {toolsSeen} appel(s) d'outil" : "") + ((finish.Length > 0) ? (" · " + finish) : "");
			}
			return result;
		}
		catch (Exception ex)
		{
			return "Erreur : " + ex.Message;
		}
	}

	private static string Head(string text)
	{
		string text2 = text.Replace("\r", " ").Replace("\n", " ").Trim();
		return (text2.Length <= 160) ? text2 : (text2.Substring(0, 160) + "…");
	}

	private static void RunSkillsCheck(string question, string path)
	{
		StringBuilder report = new StringBuilder();
		try
		{
			Skills skills = new Skills();
			report.AppendLine("Dossier : " + Skills.Folder);
			report.AppendLine($"Compétences : {skills.All.Count}");
			report.AppendLine(skills.Describe());
			IReadOnlyList<Skill> readOnlyList = skills.Match(question);
			report.AppendLine();
			report.AppendLine("Question : " + question);
			report.AppendLine("Retenues : " + ((readOnlyList.Count == 0) ? "aucune" : string.Join(", ", readOnlyList.Select((Skill skill) => skill.Name))));
			string text = skills.PromptFor(question);
			report.AppendLine($"Texte ajouté au prompt : {text.Length} caractères");
			report.AppendLine(text);
		}
		catch (Exception ex)
		{
			report.AppendLine("Erreur : " + ex.Message);
		}
		File.WriteAllText(path, report.ToString());
		Application.Current.Shutdown();
	}

	private async void RunMcpCheckAsync(string path)
	{
		StringBuilder report = new StringBuilder();
		try
		{
			AppConfig config = AppConfig.Load();
			SecretStore secrets = new SecretStore();
			EntService ent = new EntService(config, secrets);
			MoodleClient moodle = new MoodleClient(config, secrets);
			Brain brain = new Brain(ent, moodle);
			Skills skills = new Skills();
			report.AppendLine("Fichier : " + McpSettings.FilePath);
			using McpHost mcp = new McpHost(McpSettings.Load());
			report.AppendLine(await mcp.RefreshAsync());
			report.AppendLine($"Outils exposés : {mcp.Tools.Count}");
			foreach (McpHost.McpTool tool in mcp.Tools)
			{
				report.AppendLine($"- {tool.ToolName} ({tool.Server} → {tool.Name}) : {tool.Description}");
			}
			ToolBox tools = new ToolBox(ent, moodle, brain, config, skills, mcp);
			report.AppendLine($"Schéma contrôle actif : {CountTools(tools.ToolsSchema(computer: true))} outils");
			report.AppendLine($"Schéma contrôle coupé : {CountTools(tools.ToolsSchema(computer: false))} outils");
			report.AppendLine($"Serveurs lancés : {mcp.Sessions}");
			await mcp.TestAsync();
			await mcp.TestAsync();
			report.AppendLine($"Serveurs après deux « Tester » : {mcp.Sessions}");
			report.AppendLine("Compétences : " + await tools.RunAsync("competences", "{}"));
			if (mcp.Tools.Count > 0)
			{
				McpHost.McpTool first = mcp.Tools[0];
				string arguments = (first.Name.Contains("echo", StringComparison.OrdinalIgnoreCase) ? "{\"texte\":\"bonjour\"}" : "{}");
				report.AppendLine();
				report.AppendLine($"Appel réel {first.ToolName} {arguments} :");
				report.AppendLine(await tools.RunAsync(first.ToolName, arguments));
				bool saved = config.Control.Enabled;
				config.Control.Enabled = false;
				report.AppendLine();
				report.AppendLine("Même appel, contrôle coupé : " + await tools.RunAsync(first.ToolName, arguments));
				config.Control.Enabled = saved;
			}
		}
		catch (Exception ex)
		{
			report.AppendLine("Erreur : " + ex.Message);
		}
		File.WriteAllText(path, report.ToString());
		Application.Current.Shutdown();
	}

	private static int CountTools(string schema)
	{
		using JsonDocument jsonDocument = JsonDocument.Parse(schema);
		return jsonDocument.RootElement.GetArrayLength();
	}

	private async void RunToolsCheckAsync(string question, string path)
	{
		StringBuilder report = new StringBuilder();
		try
		{
			AppConfig config = AppConfig.Load();
			SecretStore secrets = new SecretStore();
			EntService ent = new EntService(config, secrets);
			MoodleClient moodle = new MoodleClient(config, secrets);
			Brain brain = new Brain(ent, moodle);
			Skills skills = new Skills();
			using McpHost mcp = new McpHost(McpSettings.Load());
			await mcp.StartAsync();
			ToolBox tools = new ToolBox(ent, moodle, brain, config, skills, mcp);
			LlmClient llm = new LlmClient(config, secrets, tools);
			List<TurnMessage> turns = new List<TurnMessage> { TurnMessage.Invite(question) };
			ToolTurn turn = await llm.ProposeToolsAsync(turns, "Tu es Jarvis, l'assistant de cet ordinateur. Tu disposes d'outils. Dès que l'élève demande une action ou une donnée réelle, appelle l'outil adapté. Ne demande pas la permission dans le texte : l'application affiche elle-même la confirmation. N'invente jamais un résultat que l'outil n'a pas renvoyé.");
			report.AppendLine("Fournisseur : " + ((turn.Provider.Length == 0) ? "aucun" : turn.Provider));
			if (turn.Provider.Length == 0 && llm.LastToolError.Length > 0)
			{
				report.AppendLine("Refus : " + llm.LastToolError);
			}
			report.AppendLine("Appels demandés : " + turn.Calls.Count);
			if (turn.Calls.Count > 0)
			{
				turns.Add(TurnMessage.AssistantCalls(turn.Calls));
				foreach (ToolCall call in turn.Calls)
				{
					report.AppendLine($"- {call.Name} {call.Arguments}");
					string result = await tools.RunAsync(call.Name, call.Arguments);
					report.AppendLine("  → " + result.Replace("\r", "").Split('\n')[0]);
					turns.Add(TurnMessage.ToolResult(call, result));
				}
				string answer = await llm.StreamAsync(turns, "Tu es Jarvis.", turn.Provider, (string _) =>
				{
				});
				report.AppendLine();
				report.AppendLine("Réponse : " + answer);
			}
			else
			{
				report.AppendLine("Réponse sans outil : " + await llm.StreamAsync(turns, "Tu es Jarvis.", turn.Provider, (string _) =>
				{
				}));
			}
		}
		catch (Exception ex)
		{
			report.AppendLine("Erreur : " + ex.Message);
		}
		File.WriteAllText(path, report.ToString());
		Application.Current.Shutdown();
	}

	private async void RunBrainSyncAsync(string path)
	{
		StringBuilder report = new StringBuilder();
		try
		{
			AppConfig config = AppConfig.Load();
			SecretStore secrets = new SecretStore();
			Brain brain = new Brain(moodle: new MoodleClient(config, secrets), ent: new EntService(config, secrets));
			bool ok = await brain.SyncAsync();
			report.AppendLine($"Coffre : {brain.Root}");
			report.AppendLine("Synchro : " + (ok ? "ok" : "échec") + ((brain.LastError.Length > 0) ? (" (" + brain.LastError + ")") : ""));
			if (Directory.Exists(brain.Root))
			{
				foreach (string file in Directory.EnumerateFiles(brain.Root, "*.md", SearchOption.AllDirectories))
				{
					report.AppendLine($"{System.IO.Path.GetRelativePath(brain.Root, file)} — {new FileInfo(file).Length} octets");
				}
			}
		}
		catch (Exception ex)
		{
			report.AppendLine("Erreur : " + ex.Message);
		}
		File.WriteAllText(path, report.ToString());
		Application.Current.Shutdown();
	}

	private void RunBrainRecall(string question, string path)
	{
		AppConfig config = AppConfig.Load();
		SecretStore secrets = new SecretStore();
		Brain brain = new Brain(new EntService(config, secrets), new MoodleClient(config, secrets));
		string text = brain.Recall(question);
		File.WriteAllText(path, (text.Length == 0) ? "(rien trouvé)" : text);
		Application.Current.Shutdown();
	}

	private async void RunMoodleCheckAsync(string path)
	{
		StringBuilder report = new StringBuilder();
		try
		{
			AppConfig config = AppConfig.Load();
			SecretStore secrets = new SecretStore();
			MoodleClient moodle = new MoodleClient(config, secrets);
			report.AppendLine("Adresse : " + moodle.BaseUrl());
			report.AppendLine("Jeton : " + ((secrets.Get("moodle").Length > 0) ? "présent" : "absent"));
			if (!moodle.Configured)
			{
				report.AppendLine("Configuration incomplète : il faut l'adresse et le jeton.");
			}
			else
			{
				report.AppendLine("Site : " + await moodle.SiteNameAsync());
				IReadOnlyList<MoodleTask> tasks = await moodle.UpcomingAsync(21);
				report.AppendLine($"Échéances à venir : {tasks.Count}");
				foreach (MoodleTask task in tasks.Take(10))
				{
					report.AppendLine($"  {task.Label} [{task.Kind}] {task.Course}");
				}

				// Les trois lectures nouvelles, passées par l'outil lui-même : le
				// rapport relit exactement le texte que le modèle recevra.
				EntService ent = new EntService(config, secrets);
				ToolBox tools = new ToolBox(ent, moodle, new Brain(ent, moodle), config);
				IReadOnlyList<MoodleCourse> courses = await moodle.CoursesAsync();
				string firstCourse = courses.FirstOrDefault()?.Name ?? "";
				report.AppendLine();
				report.AppendLine("— moodle_notes —");
				report.AppendLine(await tools.RunAsync("moodle_notes", "{}"));
				report.AppendLine("— moodle_contenu (« " + firstCourse + " ») —");
				report.AppendLine(await tools.RunAsync("moodle_contenu",
					System.Text.Json.JsonSerializer.Serialize(new { cours = firstCourse })));
				report.AppendLine("— moodle_rendus —");
				report.AppendLine(await tools.RunAsync("moodle_rendus", "{\"jours\":14}"));
			}
		}
		catch (Exception ex)
		{
			report.AppendLine("Erreur : " + ex.Message);
		}
		try
		{
			File.WriteAllText(path, report.ToString());
		}
		catch (Exception ex) when ((ex is IOException || ex is UnauthorizedAccessException) ? true : false)
		{
		}
		Application.Current.Shutdown();
	}

	private async void RunSchoolBriefAsync(string question, string path)
	{
		string text;
		try
		{
			AppConfig config = AppConfig.Load();
			SecretStore secrets = new SecretStore();
			SchoolContext school = new SchoolContext(new EntService(config, secrets), new MoodleClient(config, secrets));
			text = await school.BuildAsync(question);
		}
		catch (Exception ex)
		{
			text = "Erreur : " + ex.Message;
		}
		try
		{
			File.WriteAllText(path, $"Question : {question}\n\n{text}\n");
		}
		catch (Exception ex) when ((ex is IOException || ex is UnauthorizedAccessException) ? true : false)
		{
		}
		Application.Current.Shutdown();
	}

	private static void RunWakeProbe(string input, string output)
	{
		StringBuilder report = new StringBuilder();
		try
		{
			using WaveFileReader waveFileReader = new WaveFileReader(input);
			report.AppendLine($"WAV {waveFileReader.WaveFormat.SampleRate} Hz, {waveFileReader.WaveFormat.Channels} canal(aux), {waveFileReader.WaveFormat.BitsPerSample} bits");
			byte[] array = new byte[waveFileReader.Length];
			int read = waveFileReader.Read(array, 0, array.Length);
			short[] array2 = new short[read / 2];
			Buffer.BlockCopy(array, 0, array2, 0, array2.Length * 2);
			using WakeDetector wakeDetector = new WakeDetector(WakeWord.Folder);
			float num = 0f;
			for (int i = 0; i + 1280 <= array2.Length; i += 1280)
			{
				short[] array3 = new short[1280];
				Array.Copy(array2, i, array3, 0, 1280);
				num = Math.Max(num, wakeDetector.Push(array3));
			}
			report.AppendLine($"meilleure note : {num:0.000}");
		}
		catch (Exception ex)
		{
			report.AppendLine("Erreur : " + ex);
		}
		try
		{
			File.WriteAllText(output, report.ToString());
		}
		catch (Exception ex)
		{
		    Log.Error("erreur ignorée", ex);
		}
		Application.Current.Shutdown();
	}

	/// <summary>
	/// Rend l'icône de Jarvis : la boule au repos, sur fond transparent, à la
	/// taille demandée. tools/make-icon.ps1 s'en sert pour le PNG de l'interface
	/// et pour l'ICO multi-tailles : la marque de Windows est la boule, pas un
	/// logo séparé qui finit par diverger.
	/// </summary>
	private static void RunIcon(string path, int size)
	{
		size = Math.Clamp(size, 16, 1024);
		// Sous 32 px, l'icône est un disque uni avec les yeux : le grain
		// mangeait le visage dans la barre des tâches.
		OrbView.NoGrain = size < 32;
		OrbView.Still = true;
		// La case de la barre des tâches est pleine chez les autres applications :
		// à 84 %, la boule paraissait plus petite que ses voisines.
		OrbView.Fill = 1.14;
		OrbView orb = new OrbView { Width = size, Height = size };
		orb.Measure(new Size(size, size));
		orb.Arrange(new Rect(0, 0, size, size));
		orb.UpdateLayout();
		RenderTargetBitmap bitmap = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
		bitmap.Render(orb);
		PngBitmapEncoder encoder = new PngBitmapEncoder();
		encoder.Frames.Add(BitmapFrame.Create(bitmap));
		using (FileStream stream = File.Create(path))
		{
			encoder.Save(stream);
		}
		Application.Current.Shutdown();
	}

	/// <summary>
	/// Capture un menu ouvert : contexte de la boule, menu « Modèle » d'un
	/// tableau, ou liste déroulante des réglages. Le menu est un Popup, hors de
	/// l'arbre de la fenêtre : on rend les deux puis on les compose à leur
	/// position réelle à l'écran.
	/// </summary>
	private static async void CaptureMenu(string path, string fileName)
	{
		AppConfig config = AppConfig.Load();
		App.ApplyLook(config);
		SecretStore secrets = new SecretStore();
		if (fileName.Contains("boule", StringComparison.OrdinalIgnoreCase))
		{
			OrbWindow orb = new OrbWindow(config, () =>
			{
			}, () =>
			{
			}, () =>
			{
			}, () =>
			{
			}, (bool _) =>
			{
			});
			orb.Show();
			await Task.Delay(500);
			ContextMenu? menu = orb.Root.ContextMenu;
			if (menu is not null)
			{
				menu.PlacementTarget = orb.Root;
				menu.Placement = PlacementMode.Right;
				menu.IsOpen = true;
				await Task.Delay(600);
				menu.UpdateLayout();
				SavePngWithPopup(orb.Root, menu, path);
				menu.IsOpen = false;
			}
			orb.Close();
		}
		else if (fileName.Contains("tableau", StringComparison.OrdinalIgnoreCase))
		{
			BoardWindow board = new BoardWindow();
			board.Show();
			board.ShowDocument(ThalesDocument());
			await Task.Delay(700);
			Button? button = FindDescendant<Button>(board, (Button b) => b.Content as string == "Modèle");
			ContextMenu? menu = button?.ContextMenu;
			if (button is not null && menu is not null)
			{
				menu.PlacementTarget = button;
				menu.Placement = PlacementMode.Bottom;
				menu.IsOpen = true;
				await Task.Delay(400);
				SavePngWithPopup(board, menu, path);
				menu.IsOpen = false;
			}
			else
			{
				SavePng(board, path);
			}
			board.Close();
		}
		else
		{
			Voice voice = new Voice(config, secrets);
			ChatService chat = new ChatService(config, secrets, voice);
			EntService ent = new EntService(config, secrets);
			MainWindow window = new MainWindow(config, secrets, voice, chat, new RevisionStore(), ent, () =>
			{
			}, () =>
			{
			}, () =>
			{
			}, (uint _, uint __) => true);
			window.Show();
			window.PreviewSettingsProfil();
			await Task.Delay(600);
			ComboBox? combo = FindDescendant<ComboBox>(window, (ComboBox c) => c.Name == "ToneBox");
			if (combo is not null)
			{
				combo.IsDropDownOpen = true;
				await Task.Delay(500);
				Popup? popup = combo.Template.FindName("PART_Popup", combo) as Popup;
				if (popup?.Child is FrameworkElement child)
				{
					SavePngWithPopup(window, child, path);
				}
				combo.IsDropDownOpen = false;
			}
			window.Close();
		}
		Application.Current.Shutdown();
	}

	/// <summary>Fenêtre de premier lancement (« Bienvenue dans Jarvis »).</summary>
	private static async void CaptureWelcome(string path)
	{
		AppConfig config = AppConfig.Load();
		App.ApplyLook(config);
		SecretStore secrets = new SecretStore();
		EntService ent = new EntService(config, secrets);
		SetupWindow window = new SetupWindow(config, secrets, ent, () =>
		{
		}, () =>
		{
		});
		window.Show();
		await Task.Delay(500);
		SavePng(window, path);
		window.Close();
		Application.Current.Shutdown();
	}

	/// <summary>
	/// La fenêtre de connexion à Mon Bureau Numérique, seule. Le navigateur
	/// embarque la vraie page du lycée : hors ligne, on voit son cadre et son
	/// état de chargement, ce qui est justement ce que la capture documente.
	/// </summary>
	private static async void CaptureEntLogin(string path)
	{
		AppConfig config = AppConfig.Load();
		App.ApplyLook(config);
		LoginWindow window = new(new EntLoginFlow(new EntAuth(config, new SecretStore())));
		window.Show();
		await Task.Delay(4000);
		SavePng(window, path);
		window.Close();
		Application.Current.Shutdown();
	}

	/// <summary>Fenêtre « Présentation de Jarvis » (Réglages → Avancé).</summary>
	private static async void CapturePresentation(string path)
	{
		AppConfig config = AppConfig.Load();
		App.ApplyLook(config);
		SecretStore secrets = new SecretStore();
		PresentationWindow window = new PresentationWindow(config, secrets);
		window.Show();
		await Task.Delay(500);
		SavePng(window, path);
		window.Close();
		Application.Current.Shutdown();
	}

	/// <summary>Rend un élément hors écran au facteur DPI demandé.</summary>
	private static RenderTargetBitmap RenderAt(FrameworkElement element, double scale)
	{
		int width = Math.Max(1, (int)Math.Round(element.ActualWidth * scale));
		int height = Math.Max(1, (int)Math.Round(element.ActualHeight * scale));
		RenderTargetBitmap bitmap = new RenderTargetBitmap(width, height, 96.0 * scale, 96.0 * scale,
			PixelFormats.Pbgra32);
		bitmap.Render(element);
		return bitmap;
	}

	/// <summary>Fenêtre + popup, composés à leur position réelle.</summary>
	private static void SavePngWithPopup(FrameworkElement root, FrameworkElement popup, string path)
	{
		RenderTargetBitmap rootBitmap = RenderAt(root, VisualTreeHelper.GetDpi(root).DpiScaleX);
		// Un popup vit dans sa propre fenêtre : le rendre directement décalait
		// son contenu hors cadre. VisualBrush le prend à sa taille, sans offset.
		var popupVisual = new DrawingVisual();
		using (DrawingContext dc = popupVisual.RenderOpen())
		{
			dc.DrawRectangle(new VisualBrush(popup), null,
				new Rect(0, 0, popup.ActualWidth, popup.ActualHeight));
		}
		var popupBitmap = new RenderTargetBitmap(
			Math.Max(1, (int)Math.Round(popup.ActualWidth * VisualTreeHelper.GetDpi(popup).DpiScaleX)),
			Math.Max(1, (int)Math.Round(popup.ActualHeight * VisualTreeHelper.GetDpi(popup).DpiScaleX)),
			96.0 * VisualTreeHelper.GetDpi(popup).DpiScaleX, 96.0 * VisualTreeHelper.GetDpi(popup).DpiScaleX,
			PixelFormats.Pbgra32);
		popupBitmap.Render(popupVisual);
		Point rootOrigin = root.PointToScreen(new Point(0, 0));
		Point popupOrigin = popup.PointToScreen(new Point(0, 0));
		double offsetX = popupOrigin.X - rootOrigin.X;
		double offsetY = popupOrigin.Y - rootOrigin.Y;
		// Le menu peut s'ouvrir à gauche ou au-dessus de la fenêtre (la boule
		// est au bord de l'écran) : on décale le tout pour rester dans l'image.
		double shiftX = Math.Max(0, -offsetX);
		double shiftY = Math.Max(0, -offsetY);
		int width = (int)Math.Ceiling(Math.Max(rootBitmap.PixelWidth + shiftX,
			offsetX + popupBitmap.PixelWidth + shiftX));
		int height = (int)Math.Ceiling(Math.Max(rootBitmap.PixelHeight + shiftY,
			offsetY + popupBitmap.PixelHeight + shiftY));
		DrawingVisual visual = new DrawingVisual();
		using (DrawingContext dc = visual.RenderOpen())
		{
			dc.DrawImage(rootBitmap, new Rect(shiftX, shiftY, rootBitmap.PixelWidth,
				rootBitmap.PixelHeight));
			dc.DrawImage(popupBitmap, new Rect(offsetX + shiftX, offsetY + shiftY,
				popupBitmap.PixelWidth, popupBitmap.PixelHeight));
		}
		RenderTargetBitmap combined = new RenderTargetBitmap(Math.Max(1, width), Math.Max(1, height),
			96, 96, PixelFormats.Pbgra32);
		combined.Render(visual);
		PngBitmapEncoder encoder = new PngBitmapEncoder();
		encoder.Frames.Add(BitmapFrame.Create(combined));
		using FileStream stream = File.Create(path);
		encoder.Save(stream);
	}

	private static T? FindDescendant<T>(DependencyObject root, Func<T, bool> match) where T : DependencyObject
	{
		int count = VisualTreeHelper.GetChildrenCount(root);
		for (int index = 0; index < count; index++)
		{
			DependencyObject child = VisualTreeHelper.GetChild(root, index);
			if (child is T typed && match(typed))
			{
				return typed;
			}
			T? found = FindDescendant(child, match);
			if (found is not null)
			{
				return found;
			}
		}
		return null;
	}

	private static void Snapshot(string path)
	{
		string fileName = System.IO.Path.GetFileName(path);
		// Menus (contextuels, déroulants) et fenêtres d'accueil : ils vivent
		// hors de l'arbre de la fenêtre, donc ils ont leur propre capture.
		if (fileName.StartsWith("menu-", StringComparison.OrdinalIgnoreCase))
		{
			CaptureMenu(path, fileName);
			return;
		}
		if (fileName.StartsWith("bienvenue", StringComparison.OrdinalIgnoreCase)
			|| fileName.StartsWith("setup", StringComparison.OrdinalIgnoreCase))
		{
			CaptureWelcome(path);
			return;
		}
		if (fileName.StartsWith("presentation", StringComparison.OrdinalIgnoreCase))
		{
			CapturePresentation(path);
			return;
		}
		if (fileName.StartsWith("ent-", StringComparison.OrdinalIgnoreCase))
		{
			CaptureEntLogin(path);
			return;
		}
		if (fileName.StartsWith("bubble", StringComparison.OrdinalIgnoreCase) || fileName.StartsWith("rappel", StringComparison.OrdinalIgnoreCase))
		{
			App.ApplyLook(AppConfig.Load());
			if (fileName.StartsWith("bubble", StringComparison.OrdinalIgnoreCase))
			{
				BubbleWindow bubble = new BubbleWindow();
				bubble.ShowText("Continue : on peut tracer la courbe sans lever le crayon. Dérivable : en plus, elle a une tangente en chaque point.", new Rect(1200.0, 640.0, 56.0, 56.0), SystemParameters.WorkArea);
				((DispatcherObject)bubble).Dispatcher.BeginInvoke((Delegate)(Action)(async () =>
				{
					await Task.Delay(400);
					SavePng((FrameworkElement)bubble.Content, path);
					bubble.Close();
					Application.Current.Shutdown();
				}), Array.Empty<object>());
			}
			else
			{
				ReminderWindow toast = new ReminderWindow();
				toast.ShowReminder("Des devoirs à rendre", "• Mathématiques — Exercices 12 à 15 (demain)" + Environment.NewLine + "• Histoire — Fiche de révision (demain)");
				((DispatcherObject)toast).Dispatcher.BeginInvoke((Delegate)(Action)(async () =>
				{
					await Task.Delay(400);
					SavePng((FrameworkElement)toast.Content, path);
					toast.Close();
					Application.Current.Shutdown();
				}), Array.Empty<object>());
			}
			return;
		}
		if (fileName.StartsWith("orb", StringComparison.OrdinalIgnoreCase) || fileName.Contains("-orb", StringComparison.OrdinalIgnoreCase))
		{
			AppConfig appConfig = AppConfig.Load();
			App.ApplyLook(appConfig);
			// 152 DIP reproduit la fenêtre des captures d'origine : image de
			// 228 px à 150 %, corps de 152 px, centre en (114, 114).
			// Culture invariante : « 165.7 » était lu 1657 sur un système français,
			// et la capture ne montrait pas l'angle demandé.
			appConfig.Ui.OrbSize = double.TryParse(Environment.GetEnvironmentVariable("JARVIS_ORB_SIZE"),
				System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture,
				out double orbSize) && orbSize > 32 ? orbSize : 120.0;
			OrbView.Still = Environment.GetEnvironmentVariable("JARVIS_ORB_STILL") == "1";
			OrbView.StillAngle = double.TryParse(Environment.GetEnvironmentVariable("JARVIS_ORB_ANGLE"),
				System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture,
				out double orbAngle) ? orbAngle : 0;
			OrbWindow preview = new OrbWindow(appConfig, () =>
			{
			}, () =>
			{
			}, () =>
			{
			}, () =>
			{
			}, (bool _) =>
			{
			});
			preview.Show();
			preview.SetState(path.Contains("ecoute", StringComparison.OrdinalIgnoreCase) ? OrbState.Listening : (path.Contains("parole", StringComparison.OrdinalIgnoreCase) ? OrbState.Talking : (path.Contains("reflexion", StringComparison.OrdinalIgnoreCase) ? OrbState.Thinking : OrbState.Idle)));
			if (path.Contains("minuteur", StringComparison.OrdinalIgnoreCase))
			{
				preview.SetProgress(0.64);
			}
			((DispatcherObject)preview).Dispatcher.BeginInvoke((Delegate)(Action)(async () =>
			{
				await Task.Delay(500);
				SavePng(preview.Root, path);
				preview.Close();
				Application.Current.Shutdown();
			}), Array.Empty<object>());
			return;
		}
		AppConfig config = AppConfig.Load();
		App.ApplyLook(config);
		SecretStore secrets = new SecretStore();
		Voice voice = new Voice(config, secrets);
		ChatService chat = new ChatService(config, secrets, voice);
		EntService ent = new EntService(config, secrets);
		MainWindow window = new MainWindow(config, secrets, voice, chat, new RevisionStore(), ent, () =>
		{
		}, () =>
		{
		}, () =>
		{
		}, (uint _, uint __) => true);
		window.Show();
		// Facteur d'échelle simulé (1.25, 1.5) : la fenêtre prend la place qu'elle
		// aurait sur un écran à ce pourcentage, sans toucher au réglage Windows.
		if (double.TryParse((Environment.GetEnvironmentVariable("JARVIS_UI_SCALE") ?? "")
				.Replace(',', '.'), System.Globalization.NumberStyles.Float,
				System.Globalization.CultureInfo.InvariantCulture, out double uiScale) && uiScale >= 1)
		// 1 = la fenêtre telle qu'elle serait sur un écran à 100 %.
		{
			window.FitToWorkArea(uiScale);
		}
		bool settings = path.EndsWith("-settings.png", StringComparison.OrdinalIgnoreCase) || path.EndsWith("-settings-settings.png", StringComparison.OrdinalIgnoreCase);
		bool empty = path.EndsWith("-empty.png", StringComparison.OrdinalIgnoreCase);
		bool schedule = path.EndsWith("-schedule.png", StringComparison.OrdinalIgnoreCase);
		bool settingsProfil = path.Contains("settings-profil", StringComparison.OrdinalIgnoreCase);
		bool settingsMicro = path.Contains("settings-micro", StringComparison.OrdinalIgnoreCase);
		bool settingsEcole = path.Contains("settings-ecole", StringComparison.OrdinalIgnoreCase);
		bool settingsPlugins = path.Contains("settings-plugins", StringComparison.OrdinalIgnoreCase);
		bool settingsCloud = path.Contains("settings-cloud", StringComparison.OrdinalIgnoreCase);
		bool settingsServices = path.Contains("settings-services", StringComparison.OrdinalIgnoreCase);
		bool settingsAvance = path.Contains("settings-avance", StringComparison.OrdinalIgnoreCase);
		bool settingsVoice = path.Contains("settings-voix", StringComparison.OrdinalIgnoreCase);
		bool settingsEnt = path.Contains("settings-monent", StringComparison.OrdinalIgnoreCase);
		bool settingsBottom = path.Contains("settings-ent", StringComparison.OrdinalIgnoreCase);
		bool settingsWake = path.Contains("settings-wake", StringComparison.OrdinalIgnoreCase);
		bool settingsKeys = path.Contains("settings-cles", StringComparison.OrdinalIgnoreCase);
		bool settingsMoodle = path.Contains("settings-moodle", StringComparison.OrdinalIgnoreCase);
		bool homework = path.EndsWith("-homework.png", StringComparison.OrdinalIgnoreCase);
		bool notesPreview = path.EndsWith("-notes.png", StringComparison.OrdinalIgnoreCase);
		bool revision = path.EndsWith("-revision.png", StringComparison.OrdinalIgnoreCase);
		bool quizPreview = path.Contains("-quiz", StringComparison.OrdinalIgnoreCase);
		bool loadingPreview = path.Contains("-attente", StringComparison.OrdinalIgnoreCase);
		bool chatPreview = path.EndsWith("-chat.png", StringComparison.OrdinalIgnoreCase);
		bool markdownPreview = path.EndsWith("-md.png", StringComparison.OrdinalIgnoreCase);
		// Le panneau de réflexion et le rail masqué n'ont pas d'état dans le
		// dossier de l'élève : la capture les fabrique exprès.
		bool thinkingPreview = path.Contains("-reflexion", StringComparison.OrdinalIgnoreCase);
		bool railPreview = path.Contains("-rail-cache", StringComparison.OrdinalIgnoreCase);
		((DispatcherObject)window).Dispatcher.BeginInvoke((Delegate)(Func<Task>)(async () =>
		{
			if (settingsProfil)
			{
				window.PreviewSettingsProfil();
			}
			else if (settingsMicro)
			{
				window.PreviewSettingsMicro();
			}
			else if (settingsEcole)
			{
				window.PreviewSettingsEcole();
			}
			else if (settingsCloud)
			{
				window.PreviewSettingsCloud();
			}
			else if (settingsPlugins)
			{
				window.PreviewSettingsPlugins();
			}
			else if (settingsServices)
			{
				window.PreviewSettingsServices();
			}
			else if (settingsAvance)
			{
				window.PreviewSettingsAvance();
			}
			else if (settingsMoodle)
			{
				window.PreviewSettingsMoodle();
			}
			else if (settingsWake)
			{
				window.PreviewSettingsWake();
			}
			else if (settingsKeys)
			{
				window.PreviewSettingsKeys();
			}
			else if (settingsVoice)
			{
				window.PreviewSettingsVoice();
			}
			else if (settingsEnt)
			{
				window.PreviewSettingsEnt();
			}
			else if (settingsBottom)
			{
				window.PreviewSettingsBottom();
			}
			else if (settings)
			{
				window.ShowSettings();
			}
			else if (schedule)
			{
				window.PreviewSchedule(SampleDays());
			}
			else if (homework)
			{
				window.PreviewHomework(SampleHomework());
			}
			else if (notesPreview)
			{
				window.PreviewNotes(
					[
						new EntRecord("Mathématiques", "Contrôle — dérivées", "2026-11-18", "14/20 · moyenne de la classe 11,2"),
						new EntRecord("Histoire-Géographie", "DM — la Révolution française", "2026-11-10", "16/20"),
						new EntRecord("Anglais", "Oral — présentation", "2026-10-06", "13/20"),
					],
					[
						new EntRecord("Mathématiques", "Absence", "2026-11-17", "Séance de 8 h, justifiée"),
					]);
			}
			else if (revision)
			{
				window.PreviewRevision();
			}
			else if (quizPreview)
			{
				window.PreviewQuiz();
			}
			else if (loadingPreview)
			{
				window.PreviewLoading();
			}
			else if (markdownPreview)
			{
				chat.Messages.Add(new ChatMessage("user", "Explique-moi les fractions simplement."));
				chat.Messages.Add(new ChatMessage("assistant", "Une fraction, c'est **un partage en parts égales** : le nombre du bas dit en combien de parts on coupe, celui du haut combien on en prend.\r\n\r\n## Un exemple\r\n\r\nDans 3/4, on coupe une pizza en **4 parts** et on en mange **3**.\r\n\r\n- le bas (4) : le nombre total de parts ;\r\n- le haut (3) : les parts prises.\r\n\r\n| Fraction | Décimal |\r\n|---|---|\r\n| 1/2 | 0,5 |\r\n| 3/4 | 0,75 |\r\n\r\n> Astuce : 2/4 et 1/2 donnent la même quantité."));
			}
			else if (thinkingPreview)
			{
				window.PreviewThinking();
			}
			else if (railPreview)
			{
				window.PreviewRailHidden();
			}
			else if (chatPreview)
			{
				chat.Messages.Add(new ChatMessage("user", "C'est quoi la différence entre continue et dérivable ?"));
				chat.Messages.Add(new ChatMessage("assistant", "Continue : on peut tracer la courbe sans lever le crayon. Dérivable : en plus, elle a une tangente en chaque point. Pour |x| en 0, les pentes à gauche et à droite diffèrent, donc la fonction est continue mais pas dérivable."));
			}
			else if (!empty)
			{
				chat.Messages.Add(new ChatMessage("user", "Explique-moi la photosynthèse simplement."));
				chat.Messages.Add(new ChatMessage("assistant", "La photosynthèse permet aux plantes de fabriquer leur nourriture à partir de lumière, d'eau et de dioxyde de carbone. La chlorophylle capte la lumière, puis la plante transforme ces éléments en glucose et libère de l'oxygène."));
			}
			await Task.Delay(300);
			SavePng((FrameworkElement)window.Content, path);
			window.AllowClose();
			window.Close();
			Application.Current.Shutdown();
		}), Array.Empty<object>());
	}

	private async void RunEntSearchAsync(string text, string path)
	{
		EntSchoolFinder finder = new EntSchoolFinder();
		try
		{
			IEnumerable<string> lines = (await finder.SearchAsync(text)).Select((EntSchool school) => $"{school.Name} — {school.City} | {school.EmsCode} | {school.WellKnown}");
			File.WriteAllLines(path, lines.DefaultIfEmpty("aucun résultat"));
		}
		catch (Exception ex)
		{
			Exception error = ex;
			File.WriteAllText(path, "ERREUR " + error.GetType().Name + " : " + error.Message);
		}
		finally
		{
			Shutdown();
		}
	}

	private void RunMotionCheck(string path)
	{
		Window window = new Window
		{
			Width = 360.0,
			Height = 240.0,
			WindowStyle = WindowStyle.None,
			ShowInTaskbar = false,
			Background = Brushes.White,
			Left = 40.0,
			Top = 40.0
		};
		Grid root = new Grid();
		window.Content = root;
		Button button = new Button
		{
			Style = (Style)Resources["CircleButton"],
			Width = 42.0,
			Height = 42.0,
			HorizontalAlignment = HorizontalAlignment.Left,
			VerticalAlignment = VerticalAlignment.Top,
			Margin = new Thickness(24.0)
		};
		TextBlock glyph = new TextBlock
		{
			Text = "\ue724"
		};
		button.Content = glyph;
		Border rule = new Border
		{
			Style = (Style)Resources["TitleRule"],
			Margin = new Thickness(24.0, 90.0, 0.0, 0.0)
		};
		Grid host = new Grid
		{
			Width = 200.0,
			Height = 60.0,
			Margin = new Thickness(24.0, 120.0, 0.0, 0.0),
			HorizontalAlignment = HorizontalAlignment.Left
		};
		StackPanel bars = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			Margin = new Thickness(24.0, 190.0, 0.0, 0.0),
			HorizontalAlignment = HorizontalAlignment.Left
		};
		for (int i = 0; i < 4; i++)
		{
			bars.Children.Add(new Border
			{
				Width = 3.0,
				Height = 12.0,
				Background = Brushes.SteelBlue
			});
		}
		StackPanel dots = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			Margin = new Thickness(150.0, 190.0, 0.0, 0.0),
			HorizontalAlignment = HorizontalAlignment.Left
		};
		for (int j = 0; j < 3; j++)
		{
			dots.Children.Add(new Ellipse
			{
				Width = 8.0,
				Height = 8.0,
				Fill = Brushes.SteelBlue,
				Margin = new Thickness(0.0, 0.0, 5.0, 0.0)
			});
		}
		root.Children.Add(button);
		root.Children.Add(rule);
		root.Children.Add(host);
		root.Children.Add(bars);
		root.Children.Add(dots);
		window.Loaded += async (object _, RoutedEventArgs _) =>
		{
			try
			{
				await Dispatcher.Yield((DispatcherPriority)6);
				// La mesure du brief : moins de 3 % au repos, moins de 8 % en
				// animation, en pourcentage du processeur entier.
				Process process = Process.GetCurrentProcess();
				TimeSpan cpuStart = process.TotalProcessorTime;
				Stopwatch animatedWatch = Stopwatch.StartNew();
				Motion.Pop(button);
				Motion.Send(glyph, button);
				Motion.MicRing(button, listening: true);
				Motion.MicRing(button, listening: false);
				Motion.DrawRule(rule);
				Motion.PageIn(host, 1);
				Motion.MessageIn(glyph);
				Motion.Equalizer(bars, listening: true);
				Motion.Typing(dots, running: true);
				Border indicator = new Border
				{
					Width = 100.0,
					Height = 38.0
				};
				root.Children.Add(indicator);
				Motion.SlideTo(indicator, 0.0, animate: false);
				Motion.SlideTo(indicator, 40.0, animate: true);
				await Task.Delay(500);
				Motion.SlideTo(indicator, 80.0, animate: true);
				Transform renderTransform = indicator.RenderTransform;
				if (renderTransform is TranslateTransform transform && transform.Y < 39.0)
				{
					throw new InvalidOperationException("La pastille de navigation repart du haut du menu.");
				}
				await Task.Delay(1800);
				animatedWatch.Stop();
				double animated = CpuPercent(process, cpuStart, animatedWatch);
				Motion.Equalizer(bars, listening: false);
				Motion.Typing(dots, running: false);
				await Task.Delay(400);
				TimeSpan idleStart = process.TotalProcessorTime;
				Stopwatch idleWatch = Stopwatch.StartNew();
				await Task.Delay(1200);
				idleWatch.Stop();
				double idle = CpuPercent(process, idleStart, idleWatch);
				bool pass = animated < 8.0 && idle < 3.0;
				File.WriteAllText(path, (pass ? "ok" : "FAIL")
					+ string.Create(CultureInfo.InvariantCulture,
						$" idle={idle:0.0}% animation={animated:0.0}%{Environment.NewLine}"));
			}
			catch (Exception ex)
			{
				Exception error = ex;
				File.WriteAllText(path, "FAIL" + Environment.NewLine + error.GetType().Name + " : " + error.Message);
			}
			finally
			{
				window.Close();
				Shutdown();
			}
		};
		window.Show();
	}

	/// <summary>Part du processeur entier consommée pendant la fenêtre mesurée.</summary>
	private static double CpuPercent(Process process, TimeSpan start, Stopwatch watch) =>
		100.0 * (process.TotalProcessorTime - start).TotalMilliseconds
		/ Math.Max(1.0, watch.Elapsed.TotalMilliseconds * Environment.ProcessorCount);

	private async Task RunAuraLiveAsync(string folder)
	{
		StringBuilder report = new StringBuilder();
		try
		{
			Directory.CreateDirectory(folder);
			bool clicked = false;
			Button button = new Button
			{
				Content = "Cible du clic",
				Width = 190.0,
				Height = 56.0,
				HorizontalAlignment = HorizontalAlignment.Center,
				VerticalAlignment = VerticalAlignment.Center
			};
			button.Click += (object _, RoutedEventArgs _) =>
			{
				clicked = true;
			};
			Window target = new Window
			{
				Title = "Cible de test",
				Width = 400.0,
				Height = 260.0,
				Left = 220.0,
				Top = 200.0,
				ShowInTaskbar = false,
				Content = button
			};
			target.Show();
			await Task.Delay(600);
			Point center = button.PointToScreen(new Point(button.ActualWidth / 2.0, button.ActualHeight / 2.0));
			report.AppendLine($"Cible en ({center.X:0}, {center.Y:0}).");
			await ComputerTools.CaptureAsync();
			await Task.Delay(400);
			await ShootAsync(System.IO.Path.Combine(folder, "aura-live.png"));
			report.AppendLine("Capture d'écran faite : l'aura doit être allumée.");
			report.AppendLine("Clic réel de Jarvis : " + ComputerTools.ClickAt((int)center.X, (int)center.Y, "gauche"));
			await Task.Delay(500);
			await ShootAsync(System.IO.Path.Combine(folder, "aura-click.png"));
			report.AppendLine("La cible a reçu le clic à travers l'aura : " + clicked);
			await Task.Delay(3000);
			await ShootAsync(System.IO.Path.Combine(folder, "aura-after.png"));
			report.AppendLine("Après trois secondes sans action : l'aura doit être éteinte.");
			report.AppendLine("Second clic après extinction : " + ComputerTools.ClickAt((int)center.X, (int)center.Y, "gauche"));
			report.AppendLine("La cible a reçu les deux clics : " + clicked);
			target.Close();
		}
		catch (Exception ex)
		{
			report.AppendLine("ÉCHEC " + ex);
		}
		finally
		{
			File.WriteAllText(System.IO.Path.Combine(folder, "aura-live.txt"), report.ToString());
			Shutdown();
		}
	}

	private static async Task ShootAsync(string path)
	{
		await ComputerTools.CaptureAsync(signal: false);
		string temp = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "jarvis-ecran.png");
		if (File.Exists(temp))
		{
			File.Copy(temp, path, overwrite: true);
		}
	}

	private async void RunAuraCheckAsync(string path)
	{
		try
		{
			DesktopOverlay overlay = new DesktopOverlay();
			overlay.Flash(DesktopActivity.Mouse);
			await Task.Delay(900);
			SavePng((FrameworkElement)overlay.Content, path);
			overlay.Close();
			File.WriteAllText(path + ".txt", "ok");
		}
		catch (Exception ex)
		{
			Exception error = ex;
			File.WriteAllText(path + ".txt", error.ToString());
		}
		finally
		{
			Shutdown();
		}
	}

	private async void RunBoardJsonAsync(string jsonPath, string pngPath)
	{
		var report = new StringBuilder();
		try
		{
			(BoardDocument? document, string? error) = BoardBuilder.Build(
				JsonDocument.Parse(File.ReadAllText(jsonPath)).RootElement);
			if (document is null)
			{
				report.AppendLine("refusé : " + error);
			}
			else
			{
				report.AppendLine("tableau : " + document.Title);
				report.AppendLine("formes : " + document.Shapes.Count);
				report.AppendLine("types : " + string.Join(", ", document.Shapes.Select(shape => shape.Id + "=" + shape.Kind)));
				report.AppendLine("étapes : " + document.Steps.Count);
				report.AppendLine("contrôle : " + BoardValidator.Describe(document));
				Board.Show = (BoardDocument built) => ShowBoard(built);
				Board.Show(document);
				await Task.Delay(700);
				if (_board != null)
				{
					_board.SkipToEnd();
					await Task.Delay(250);
					SavePng((FrameworkElement)_board.Content, pngPath);
					_board.Close();
				}
			}
		}
		catch (Exception ex)
		{
			report.AppendLine("échec : " + ex);
		}
		finally
		{
			File.WriteAllText(pngPath + ".txt", report.ToString());
			Shutdown();
		}
	}

	private async void RunBoardCheckAsync(string path)
	{
		try
		{
			var board = new BoardWindow
			{
				Width = 880.0,
				Height = 590.0,
				Left = 40.0,
				Top = 40.0,
			};
			board.ShowDocument(ThalesDocument());
			await Task.Delay(400);
			board.SkipToEnd();
			await Task.Delay(300);
			SavePng((FrameworkElement)board.Content, path);
			board.Close();
			File.WriteAllText(path + ".txt", "ok");
		}
		catch (Exception ex)
		{
			File.WriteAllText(path + ".txt", ex.ToString());
		}
		finally
		{
			Shutdown();
		}
	}

	private async void RunTemplateCheckAsync(string name, string path)
	{
		try
		{
			BoardDocument document = name.ToLowerInvariant() switch
			{
				"frise" => BoardTemplates.Frise(),
				"carte" => BoardTemplates.MindMap(),
				_ => BoardTemplates.Flowchart(),
			};
			var window = new BoardWindow();
			window.ShowDocument(document);
			window.SkipToEnd();
			await Task.Delay(500);
			SavePng((FrameworkElement)window.Content, path);
			window.Close();
			File.WriteAllText(path + ".txt", "ok · " + document.Shapes.Count + " formes");
		}
		catch (Exception ex)
		{
			File.WriteAllText(path + ".txt", ex.ToString());
		}
		finally
		{
			Shutdown();
		}
	}

	private async void RunExportCheckAsync(string path)
	{
		try
		{
			var window = new BoardWindow();
			window.ShowDocument(BoardTemplates.Frise());
			window.SkipToEnd();
			await Task.Delay(500);
			window.ExportTo(path);
			window.Close();
			File.WriteAllText(path + ".txt", File.Exists(path) ? "ok" : "absent");
		}
		catch (Exception ex)
		{
			File.WriteAllText(path + ".txt", ex.ToString());
		}
		finally
		{
			Shutdown();
		}
	}

	private async void RunShareCheckAsync(string path)
	{
		var report = new StringBuilder();
		BoardShare? host = null;
		BoardShare? client = null;
		try
		{
			BoardDocument document = ThalesDocument();
			var received = new TaskCompletionSource<BoardDocument>(TaskCreationOptions.RunContinuationsAsynchronously);
			host = BoardShare.StartHost();
			client = BoardShare.StartGuest("127.0.0.1", host.Code);
			client.DocumentReceived += shared => received.TrySetResult(shared);

			await Task.Delay(300);
			host.Publish(document);
			BoardDocument sharedDocument = await received.Task.WaitAsync(TimeSpan.FromSeconds(6));
			report.AppendLine("code : " + host.Code);
			report.AppendLine("titre reçu : " + sharedDocument.Title);
			report.AppendLine("formes reçues : " + sharedDocument.Shapes.Count);
			report.AppendLine("étapes reçues : " + sharedDocument.Steps.Count);
			report.AppendLine("contrôle : " + (BoardValidator.IsSound(sharedDocument) ? "valide" : "défauts"));
		}
		catch (Exception ex)
		{
			report.AppendLine("échec : " + ex);
		}
		finally
		{
			client?.Dispose();
			host?.Dispose();
		}
		File.WriteAllText(path, report.ToString());
		Shutdown();
	}

	private async void RunBoardChatCheckAsync(string path, string question)
	{
		var report = new StringBuilder();
		BoardDocument? captured = null;
		try
		{
			AppConfig config = AppConfig.Load();
			SecretStore secrets = new SecretStore();
			Voice voice = new Voice(config, secrets);
			EntService ent = new EntService(config, secrets);
			MoodleClient moodle = new MoodleClient(config, secrets);
			SchoolContext school = new SchoolContext(ent, moodle);
			Brain brain = new Brain(ent, moodle);
			Skills skills = new Skills();
			ToolBox tools = new ToolBox(ent, moodle, brain, config, skills);
			Board.Show = (BoardDocument document) =>
			{
				captured = document;
				return "ok";
			};
			var chat = new ChatService(config, secrets, voice, school, brain, tools, skills);
			await chat.SendAsync(question, speak: false);
			report.AppendLine("question : " + question);
			ChatMessage? answer = chat.Messages.LastOrDefault(message => message.Role == "assistant");
			report.AppendLine("réponse : " + (answer is null ? "aucune" : answer.Text));
			if (captured is null)
			{
				report.AppendLine("tableau : aucun");
			}
			else
			{
				report.AppendLine("tableau : " + captured.Title + " · " + captured.Shapes.Count + " forme(s)");
				report.AppendLine("types : " + string.Join(", ",
					captured.Shapes.Select(shape => shape.Id + "=" + shape.Kind)));
				report.AppendLine("libellés : " + string.Join(", ",
					captured.Shapes.OfType<BoardPolygon>()
						.Where(shape => shape.Label.Length > 0)
						.Select(shape => shape.Id + "=" + shape.Label)));
				report.AppendLine("contrôle : " + BoardValidator.Describe(captured));

				// Le carré de l'hypoténuse doit avoir un côté exactement confondu
				// avec BC : c'est le défaut qui a motivé tout ce contrôle.
				BoardLine? hypotenuse = captured.Shapes.OfType<BoardLine>()
					.FirstOrDefault(line => line.Id.Equals("bc", StringComparison.OrdinalIgnoreCase));
				if (hypotenuse is not null)
				{
					bool glued = captured.Shapes.OfType<BoardPolygon>()
						.Any(square => square.Points.Count >= 4 &&
							((Near(square.Points[0], hypotenuse.From) && Near(square.Points[1], hypotenuse.To)) ||
							 (Near(square.Points[1], hypotenuse.From) && Near(square.Points[0], hypotenuse.To))));
					report.AppendLine("carré collé à BC : " + (glued ? "OUI" : "NON"));
				}

				ShowBoard(captured);
				await Task.Delay(500);
				if (_board != null)
				{
					_board.SkipToEnd();
					await Task.Delay(300);
					SavePng((FrameworkElement)_board.Content, path + ".png");
					_board.Close();
				}
			}
		}
		catch (Exception ex)
		{
			report.AppendLine("échec : " + ex);
		}
		File.WriteAllText(path, report.ToString());
		Shutdown();
	}

	private static BoardDocument ThalesDocument()
	{
		var shapes = new List<BoardShape>
		{
			new BoardText
			{
				Id = "titre",
				At = new BoardPoint(60, 44),
				Text = "Thalès, en clair",
				Size = 30,
			},
			new BoardDot { Id = "a", At = new BoardPoint(200, 500), Style = new BoardStyle("bleu") },
			new BoardDot { Id = "b", At = new BoardPoint(820, 500), Style = new BoardStyle("bleu") },
			new BoardDot { Id = "c", At = new BoardPoint(520, 150), Style = new BoardStyle("bleu") },
			new BoardLine { Id = "ab", From = new BoardPoint(200, 500), To = new BoardPoint(820, 500) },
			new BoardLine { Id = "ac", From = new BoardPoint(200, 500), To = new BoardPoint(520, 150) },
			new BoardLine { Id = "bc", From = new BoardPoint(820, 500), To = new BoardPoint(520, 150) },
			new BoardDot { Id = "m", At = new BoardPoint(480, 500), Style = new BoardStyle("orange") },
			new BoardDot { Id = "n", At = new BoardPoint(376, 308), Style = new BoardStyle("orange") },
			new BoardLine
			{
				Id = "mn",
				From = new BoardPoint(480, 500),
				To = new BoardPoint(376, 308),
				Style = new BoardStyle("orange", 2.6, true),
			},
			new BoardText { Id = "la", At = new BoardPoint(172, 522), Text = "A", Size = 22, Style = new BoardStyle("gris") },
			new BoardText { Id = "lb", At = new BoardPoint(832, 522), Text = "B", Size = 22, Style = new BoardStyle("gris") },
			new BoardText { Id = "lc", At = new BoardPoint(512, 112), Text = "C", Size = 22, Style = new BoardStyle("gris") },
			new BoardText { Id = "lm", At = new BoardPoint(452, 522), Text = "M", Size = 20, Style = new BoardStyle("orange") },
			new BoardText { Id = "ln", At = new BoardPoint(346, 288), Text = "N", Size = 20, Style = new BoardStyle("orange") },
			new BoardText
			{
				Id = "concl",
				At = new BoardPoint(60, 140),
				Text = "AM/AB = AN/AC",
				Size = 24,
				Style = new BoardStyle("violet"),
			},
		};

		return new BoardDocument
		{
			Title = "Thalès, en clair",
			Shapes = shapes,
			Steps =
			[
				new("Thalès, en clair : je pose les trois points du triangle.", ["titre", "a", "b", "c"], [], ["a"]),
				new("Je trace les côtés AB, AC et BC.", ["ab", "ac", "bc"], [], ["bc"]),
				new("Je place M sur AB et N sur AC.", ["m", "n"], [], ["m"]),
				new("Je relie M et N : la droite est parallèle à BC.", ["mn"], [], ["mn"]),
				new("Je nomme les points.", ["la", "lb", "lc", "lm", "ln"], [], ["lc"]),
				new("Alors les rapports sont égaux.", ["concl"], [], ["concl"]),
			],
		};
	}

	private static bool Near(BoardPoint point, BoardPoint other) =>
		Math.Abs(point.X - other.X) < 0.01 && Math.Abs(point.Y - other.Y) < 0.01;

	private static void SavePng(FrameworkElement content, string path)
	{
		double dpiScaleX = VisualTreeHelper.GetDpi(content).DpiScaleX;
		RenderTargetBitmap renderTargetBitmap = new RenderTargetBitmap((int)(content.ActualWidth * dpiScaleX), (int)(content.ActualHeight * dpiScaleX), 96.0 * dpiScaleX, 96.0 * dpiScaleX, PixelFormats.Pbgra32);
		renderTargetBitmap.Render(content);
		PngBitmapEncoder pngBitmapEncoder = new PngBitmapEncoder();
		pngBitmapEncoder.Frames.Add(BitmapFrame.Create(renderTargetBitmap));
		using FileStream stream = File.Create(path);
		pngBitmapEncoder.Save(stream);
	}

	private static List<EntDay> SampleDays()
	{
		DateOnly dateOnly = new DateOnly(2026, 11, 23);
		DateOnly dateOnly2 = dateOnly.AddDays(1);
		DateOnly dateOnly3 = dateOnly.AddDays(2);
		DateOnly dateOnly4 = dateOnly.AddDays(3);
		DateOnly dateOnly5 = dateOnly.AddDays(4);
		int num = 5;
		List<EntDay> list = new List<EntDay>(num);
		CollectionsMarshal.SetCount(list, num);
		Span<EntDay> span = CollectionsMarshal.AsSpan(list);
		ref EntDay reference = ref span[0];
		DateOnly date = dateOnly;
		int num2 = 3;
		List<EntLesson> list2 = new List<EntLesson>(num2);
		CollectionsMarshal.SetCount(list2, num2);
		Span<EntLesson> span2 = CollectionsMarshal.AsSpan(list2);
		span2[0] = Lesson(dateOnly, "08:00", "09:00", "Histoire-Géographie", "La Révolution française", "B 204", "M. Morenas");
		span2[1] = Lesson(dateOnly, "09:05", "10:00", "Anglais", "", "B 112", "Mme Lambert");
		span2[2] = Lesson(dateOnly, "14:00", "15:00", "Sciences de la vie et de la Terre", "Le cycle de l'eau", "Labo 2", "Mme Petit", canceled: true);
		reference = new EntDay(date, list2);
		ref EntDay reference2 = ref span[1];
		num2 = 3;
		List<EntLesson> list3 = new List<EntLesson>(num2);
		CollectionsMarshal.SetCount(list3, num2);
		Span<EntLesson> span3 = CollectionsMarshal.AsSpan(list3);
		span3[0] = Lesson(dateOnly2, "08:00", "10:00", "Mathématiques", "Théorème de Thalès", "A 101", "M. Benali");
		span3[1] = Lesson(dateOnly2, "10:15", "11:10", "Espagnol", "", "B 108", "Mme Ortiz");
		span3[2] = Lesson(dateOnly2, "15:00", "16:00", "Éducation musicale", "", "Salle 3", "M. Riou");
		reference2 = new EntDay(dateOnly2, list3);
		ref EntDay reference3 = ref span[2];
		num2 = 2;
		List<EntLesson> list4 = new List<EntLesson>(num2);
		CollectionsMarshal.SetCount(list4, num2);
		Span<EntLesson> span4 = CollectionsMarshal.AsSpan(list4);
		span4[0] = Lesson(dateOnly3, "09:05", "10:00", "Français", "Le Cid, acte I", "A 204", "Mme Garnier");
		span4[1] = Lesson(dateOnly3, "13:30", "15:00", "EPS", "", "Gymnase", "M. Keller");
		reference3 = new EntDay(dateOnly3, list4);
		ref EntDay reference4 = ref span[3];
		num2 = 4;
		List<EntLesson> list5 = new List<EntLesson>(num2);
		CollectionsMarshal.SetCount(list5, num2);
		Span<EntLesson> span5 = CollectionsMarshal.AsSpan(list5);
		span5[0] = Lesson(dateOnly4, "08:00", "09:00", "Mathématiques", "Exercices : Thalès", "A 101", "M. Benali");
		span5[1] = Lesson(dateOnly4, "09:05", "10:00", "Histoire-Géographie", "", "B 204", "M. Morenas");
		// Deux cartes de 30 minutes : la plus courte taille de l'emploi du temps,
		// avec et sans annulation, pour que la mise en page compacte soit vue.
		span5[2] = Lesson(dateOnly4, "11:05", "11:35", "Sciences de la vie et de la Terre", "", "Labo 2", "Mme Petit", canceled: true);
		span5[3] = Lesson(dateOnly4, "13:00", "13:30", "Espagnol", "", "B 108", "Mme Ortiz");
		reference4 = new EntDay(dateOnly4, list5);
		ref EntDay reference5 = ref span[4];
		num2 = 1;
		List<EntLesson> list6 = new List<EntLesson>(num2);
		CollectionsMarshal.SetCount(list6, num2);
		CollectionsMarshal.AsSpan(list6)[0] = Lesson(dateOnly5, "10:15", "11:10", "Anglais", "", "B 112", "Mme Lambert");
		reference5 = new EntDay(dateOnly5, list6);
		return list;
	}

	private static List<EntHomework> SampleHomework()
	{
		int num = 5;
		List<EntHomework> list = new List<EntHomework>(num);
		CollectionsMarshal.SetCount(list, num);
		Span<EntHomework> span = CollectionsMarshal.AsSpan(list);
		span[0] = new EntHomework("h0", "Anglais", "Réviser les verbes irréguliers", DateTimeOffset.Now.AddDays(-2.0), Done: false, "Contrôle vendredi sur les vingt verbes de la fiche.");
		span[1] = new EntHomework("h4", "Histoire-Géographie", "Fiche de révision : la Révolution", DateTimeOffset.Now.AddHours(6.0), Done: false, "");
		span[2] = new EntHomework("h1", "Mathématiques", "Exercices 12 et 13 p. 84", DateTimeOffset.Now.AddDays(1.0), Done: false, "Appliquer le théorème de Thalès sur les deux cas de figure vus en classe. Rédiger la démonstration.");
		span[3] = new EntHomework("h2", "Français", "Lire le Cid, acte II", DateTimeOffset.Now.AddDays(3.0), Done: false, "Lire l'acte II intégralement et noter deux passages qui montrent le conflit entre Rodrigue et Chimène.");
		span[4] = new EntHomework("h3", "Sciences de la vie et de la Terre", "Schéma du cycle de l'eau", DateTimeOffset.Now.AddDays(6.0), Done: false, "");
		return list;
	}

	private static EntLesson Lesson(DateOnly day, string from, string to, string subject, string title, string room, string teacher, bool canceled = false)
	{
		return new EntLesson("1", subject, title, DateTimeOffset.Parse($"{day:yyyy-MM-dd}T{from}:00+01:00"), DateTimeOffset.Parse($"{day:yyyy-MM-dd}T{to}:00+01:00"), room, canceled, teacher, HasContent: false);
	}

}
