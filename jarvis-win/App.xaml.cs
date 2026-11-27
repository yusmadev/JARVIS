using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Media;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using Jarvis.Core;
using Jarvis.Core.Ent;
using Jarvis.Ui;
using NAudio.Wave;

namespace Jarvis;

public partial class App : Application
{
	[Serializable]
	[CompilerGenerated]
	private sealed class _003C_003Ec
	{
		public static readonly _003C_003Ec _003C_003E9 = new _003C_003Ec();

		public static DispatcherUnhandledExceptionEventHandler _003C_003E9__37_0;

		public static Action _003C_003E9__37_19;

		public static Func<(EntHomework Item, DateTimeOffset Due), string> _003C_003E9__56_0;

		public static Func<EntDay, int> _003C_003E9__70_0;

		public static Func<EntLesson, string> _003C_003E9__70_1;

		public static Func<Process, int> _003C_003E9__74_0;

		public static Func<ToolCall, string> _003C_003E9__75_0;

		public static Func<ToolCall, string> _003C_003E9__75_1;

		public static Action<string> _003C_003E9__76_1;

		public static Func<LlmStatus, string> _003C_003E9__76_0;

		public static Func<string, bool> _003C_003E9__79_1;

		public static Func<string, bool> _003C_003E9__80_0;

		public static Func<Skill, string> _003C_003E9__85_0;

		public static Action<string> _003C_003E9__88_0;

		public static Action<string> _003C_003E9__88_1;

		public static Action _003C_003E9__96_7;

		public static Action _003C_003E9__96_8;

		public static Action _003C_003E9__96_9;

		public static Action _003C_003E9__96_10;

		public static Action<bool> _003C_003E9__96_11;

		public static Action _003C_003E9__96_0;

		public static Action _003C_003E9__96_1;

		public static Action _003C_003E9__96_2;

		public static Func<uint, uint, bool> _003C_003E9__96_3;

		public static Func<EntSchool, string> _003C_003E9__97_0;

		internal void _003COnStartup_003Eb__37_0(object _, DispatcherUnhandledExceptionEventArgs args)
		{
			args.Handled = true;
			MessageBox.Show(args.Exception.Message, "Jarvis", MessageBoxButton.OK, MessageBoxImage.Exclamation);
		}

		internal void _003COnStartup_003Eb__37_19()
		{
		}

		internal string _003CCheckReminders_003Eb__56_0((EntHomework Item, DateTimeOffset Due) item)
		{
			string value = ((item.Due.ToLocalTime().Date == DateTime.Today) ? "aujourd'hui" : "demain");
			return $"• {item.Item.Subject} — {item.Item.Title} ({value})";
		}

		internal int _003CRunEntCheckAsync_003Eb__70_0(EntDay day)
		{
			return day.Lessons.Count;
		}

		internal string _003CRunEntCheckAsync_003Eb__70_1(EntLesson lesson)
		{
			return $"{lesson.Start:HH:mm} {lesson.Subject}" + (lesson.Canceled ? " (annulé)" : "");
		}

		internal int _003CRunUiTestAsync_003Eb__74_0(Process p)
		{
			return p.Id;
		}

		internal string _003CRunToolProbeAsync_003Eb__75_0(ToolCall call)
		{
			return call.Name;
		}

		internal string _003CRunToolProbeAsync_003Eb__75_1(ToolCall call)
		{
			return call.Name;
		}

		internal void _003CRunChatCheckAsync_003Eb__76_1(string _)
		{
		}

		internal string _003CRunChatCheckAsync_003Eb__76_0(LlmStatus status)
		{
			return status.Label + (status.Ready ? " prêt" : $" pause {Math.Ceiling(status.Wait.TotalSeconds)} s");
		}

		internal bool _003CRunLlmCheckAsync_003Eb__79_1(string model)
		{
			return model.Length > 0;
		}

		internal bool _003CProbeModelsAsync_003Eb__80_0(string model)
		{
			return model.Length > 0;
		}

		internal string _003CRunSkillsCheck_003Eb__85_0(Skill skill)
		{
			return skill.Name;
		}

		internal void _003CRunToolsCheckAsync_003Eb__88_0(string _)
		{
		}

		internal void _003CRunToolsCheckAsync_003Eb__88_1(string _)
		{
		}

		internal void _003CSnapshot_003Eb__96_7()
		{
		}

		internal void _003CSnapshot_003Eb__96_8()
		{
		}

		internal void _003CSnapshot_003Eb__96_9()
		{
		}

		internal void _003CSnapshot_003Eb__96_10()
		{
		}

		internal void _003CSnapshot_003Eb__96_11(bool _)
		{
		}

		internal void _003CSnapshot_003Eb__96_0()
		{
		}

		internal void _003CSnapshot_003Eb__96_1()
		{
		}

		internal void _003CSnapshot_003Eb__96_2()
		{
		}

		internal bool _003CSnapshot_003Eb__96_3(uint _, uint __)
		{
			return true;
		}

		internal string _003CRunEntSearchAsync_003Eb__97_0(EntSchool school)
		{
			return $"{school.Name} — {school.City} | {school.EmsCode} | {school.WellKnown}";
		}
	}

	private const int HotkeyId = 1;

	private const int TemporaryHotkeyId = 2;

	private const int WmHotkey = 786;

	private const uint ModAlt = 1u;

	private const uint ModControl = 2u;

	private const uint ModShift = 4u;

	private const uint ModWindows = 8u;

	private AppConfig _config = null;

	private SecretStore _secrets = null;

	private Voice _voice = null;

	private ChatService _chat = null;

	private EntService _ent = null;

	private MoodleClient _moodle = null;

	private SchoolContext _school = null;

	private Brain _brain = null;

	private Skills _skills = null;

	private McpHost _mcp = null;

	private WakeWord? _wake;

	private BargeIn? _bargeIn;




	private OrbWindow _orb = null;

	private DesktopOverlay? _aura;

	private WhiteboardWindow? _board;

	private string? _auraLive;

	private MainWindow _main = null;

	private BubbleWindow? _bubble;

	private DispatcherTimer? _focusTimer;

	private DateTime _focusEnd;

	private DateTime _lastReminder;

	private string _lastVoiceError = "";

	private Microphone? _mic;

	private HwndSource? _hotkeySource;

	private Mutex? _mutex;

	private bool _transcribing;

	private bool _snapshotMode;

	private const string MarkdownSample = "Une fraction, c'est **un partage en parts égales** : le nombre du bas dit en combien de parts on coupe, celui du haut combien on en prend.\r\n\r\n## Un exemple\r\n\r\nDans 3/4, on coupe une pizza en **4 parts** et on en mange **3**.\r\n\r\n- le bas (4) : le nombre total de parts ;\r\n- le haut (3) : les parts prises.\r\n\r\n| Fraction | Décimal |\r\n|---|---|\r\n| 1/2 | 0,5 |\r\n| 3/4 | 0,75 |\r\n\r\n> Astuce : 2/4 et 1/2 donnent la même quantité.";

	public event Action? HotkeyChanged;

	protected override void OnStartup(StartupEventArgs e)
	{
		//IL_0cf0: Unknown result type (might be due to invalid IL or missing references)
		//IL_0cf5: Unknown result type (might be due to invalid IL or missing references)
		//IL_0d05: Expected Obj, but got Unknown
		//IL_0bae: Unknown result type (might be due to invalid IL or missing references)
		//IL_0bb3: Unknown result type (might be due to invalid IL or missing references)
		//IL_0bb9: Expected Obj, but got Unknown
		//IL_1000: Unknown result type (might be due to invalid IL or missing references)
		//IL_1005: Unknown result type (might be due to invalid IL or missing references)
		//IL_1015: Expected Obj, but got Unknown
		//IL_1079: Unknown result type (might be due to invalid IL or missing references)
		//IL_1083: Expected Obj, but got Unknown
		base.OnStartup(e);
		if (e.Args.Length >= 2 && e.Args[0] == "--aura-live")
		{
			_auraLive = e.Args[1];
		}
		if (e.Args.Length >= 2 && e.Args[0] == "--snapshot")
		{
			_snapshotMode = true;
			Snapshot(e.Args[1]);
			return;
		}
		if (e.Args.Length >= 2 && e.Args[0] == "--motion-check")
		{
			_snapshotMode = true;
			RunMotionCheck(e.Args[1]);
			return;
		}
		if (e.Args.Length >= 3 && e.Args[0] == "--ent-search")
		{
			_snapshotMode = true;
			RunEntSearchAsync(e.Args[1], e.Args[2]);
			return;
		}
		if (e.Args.Length >= 2 && e.Args[0] == "--ent-check")
		{
			_snapshotMode = true;
			RunEntCheckAsync(e.Args[1]);
			return;
		}
		if (e.Args.Length >= 3 && e.Args[0] == "--voice-render")
		{
			_snapshotMode = true;
			RunVoiceRenderAsync(e.Args[1], e.Args[2]);
			return;
		}
		if (e.Args.Length >= 4 && e.Args[0] == "--computer-check")
		{
			_snapshotMode = true;
			RunComputerCheckAsync(e.Args[1], e.Args[2], e.Args[3]);
			return;
		}
		if (e.Args.Length >= 2 && e.Args[0] == "--ui-test")
		{
			_snapshotMode = true;
			RunUiTestAsync(e.Args[1]);
			return;
		}
		if (e.Args.Length >= 2 && e.Args[0] == "--llm-check")
		{
			_snapshotMode = true;
			RunLlmCheckAsync(e.Args[1]);
			return;
		}
		if (e.Args.Length >= 3 && e.Args[0] == "--skills-check")
		{
			_snapshotMode = true;
			RunSkillsCheck(e.Args[1], e.Args[2]);
			return;
		}
		if (e.Args.Length >= 2 && e.Args[0] == "--mcp-check")
		{
			_snapshotMode = true;
			RunMcpCheckAsync(e.Args[1]);
			return;
		}
		if (e.Args.Length >= 3 && e.Args[0] == "--tools-check")
		{
			_snapshotMode = true;
			RunToolsCheckAsync(e.Args[1], e.Args[2]);
			return;
		}
		if (e.Args.Length >= 2 && e.Args[0] == "--brain-sync")
		{
			_snapshotMode = true;
			RunBrainSyncAsync(e.Args[1]);
			return;
		}
		if (e.Args.Length >= 3 && e.Args[0] == "--brain-recall")
		{
			_snapshotMode = true;
			RunBrainRecall(e.Args[1], e.Args[2]);
			return;
		}
		if (e.Args.Length >= 2 && e.Args[0] == "--edge-token")
		{
			_snapshotMode = true;
			string text = EdgeToken.Generate(double.Parse(e.Args[1], CultureInfo.InvariantCulture));
			File.WriteAllText((e.Args.Length >= 3) ? e.Args[2] : "edge-token.txt", text + "\n");
			Application.Current.Shutdown();
			return;
		}
		if (e.Args.Length >= 2 && e.Args[0] == "--speech-check")
		{
			_snapshotMode = true;
			string text2 = TextClean.ToSpeech(e.Args[1]);
			File.WriteAllText((e.Args.Length >= 3) ? e.Args[2] : "speech-check.txt", text2 + "\n");
			Application.Current.Shutdown();
			return;
		}
		if (e.Args.Length >= 2 && e.Args[0] == "--md-bench")
		{
			_snapshotMode = true;
			File.WriteAllText(e.Args[1], MarkdownBench.Run() + "\n");
			Application.Current.Shutdown();
			return;
		}
		if (e.Args.Length >= 2 && e.Args[0] == "--wake-threshold-check")
		{
			_snapshotMode = true;
			Directory.CreateDirectory(AppConfig.Folder);
			File.WriteAllText(AppConfig.FilePath, "{ \"wake\": { \"enabled\": false, \"threshold\": 0.5 } }");
			AppConfig appConfig = AppConfig.Load();
			File.WriteAllText(e.Args[1], $"seuil lu : {appConfig.Wake.Threshold:0.00}, version {appConfig.Wake.ThresholdVersion}\n");
			Application.Current.Shutdown();
			return;
		}
		if (e.Args.Length >= 2 && e.Args[0] == "--tool-probe")
		{
			_snapshotMode = true;
			RunToolProbeAsync(e.Args[1], string.Join(' ', e.Args.Skip(2)));
			return;
		}
		if (e.Args.Length >= 2 && e.Args[0] == "--chat-check")
		{
			_snapshotMode = true;
			RunChatCheckAsync(e.Args[1]);
			return;
		}
		if (e.Args.Length >= 2 && e.Args[0] == "--resilience-check")
		{
			_snapshotMode = true;
			RunResilienceCheckAsync(e.Args[1]);
			return;
		}
		if (e.Args.Length >= 2 && e.Args[0] == "--oauth-check")
		{
			_snapshotMode = true;
			string text3 = OpenRouterAuth.Challenge("dBjftJeZ4CVP-mB92K27uhbUJU1p1r_wW1gFWFOEjXk");
			File.WriteAllText(e.Args[1], $"PKCE : {((text3 == "E9Melhoa2OwvFrEMTJguCHaoeK1t8URWbuGJSstw-cM") ? "conforme RFC 7636" : "ÉCART")} ({text3})\n" + "URL : " + OpenRouterAuth.AuthorizationUrl("http://127.0.0.1:9999/callback", text3) + "\n");
			Application.Current.Shutdown();
			return;
		}
		if (e.Args.Length >= 2 && e.Args[0] == "--wake-selfcheck")
		{
			_snapshotMode = true;
			File.WriteAllText(e.Args[1], WakeWord.SelfCheck() + "\n");
			Application.Current.Shutdown();
			return;
		}
		if (e.Args.Length >= 2 && e.Args[0] == "--math-check")
		{
			_snapshotMode = true;
			File.WriteAllText(e.Args[1], MathCheck.Run());
			Application.Current.Shutdown();
			return;
		}
		if (e.Args.Length >= 2 && e.Args[0] == "--aura-check")
		{
			_snapshotMode = true;
			RunAuraCheckAsync(e.Args[1]);
			return;
		}
		if (e.Args.Length >= 2 && e.Args[0] == "--board-check")
		{
			_snapshotMode = true;
			RunBoardCheckAsync(e.Args[1]);
			return;
		}
		if (e.Args.Length >= 3 && e.Args[0] == "--board-json")
		{
			_snapshotMode = true;
			RunBoardJsonAsync(e.Args[1], e.Args[2]);
			return;
		}
		if (e.Args.Length >= 3 && e.Args[0] == "--board-chat-check")
		{
			// Vraie conversation, vrai prompt, vrais outils : la scène est
			// capturée pour vérifier ce que le modèle dessine réellement.
			_snapshotMode = true;
			RunBoardChatCheckAsync(e.Args[1], string.Join(' ', e.Args.Skip(2)));
			return;
		}
		if (e.Args.Length >= 3 && e.Args[0] == "--template-check")
		{
			_snapshotMode = true;
			RunTemplateCheckAsync(e.Args[1], e.Args[2]);
			return;
		}
		if (e.Args.Length >= 2 && e.Args[0] == "--share-check")
		{
			_snapshotMode = true;
			RunShareCheckAsync(e.Args[1]);
			return;
		}
		if (e.Args.Length >= 2 && e.Args[0] == "--ui-check")
		{
			_snapshotMode = true;
			RunUiCheckAsync(e.Args[1]);
			return;
		}
		if (e.Args.Length >= 3 && e.Args[0] == "--share-instance")
		{
			_snapshotMode = true;
			RunShareInstanceAsync(e.Args[1], e.Args[2]);
			return;
		}
		if (e.Args.Length >= 2 && e.Args[0] == "--export-check")
		{
			_snapshotMode = true;
			RunExportCheckAsync(e.Args[1]);
			return;
		}
		if (e.Args.Length >= 2 && e.Args[0] == "--scroll-check")
		{
			_snapshotMode = true;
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
			File.WriteAllText(e.Args[1], report.ToString());
			Application.Current.Shutdown();
			return;
		}
		if (e.Args.Length >= 2 && e.Args[0] == "--config-check")
		{
			_snapshotMode = true;
			AppConfig probe = AppConfig.Load();
			File.WriteAllText(e.Args[1],
				$"fichier : {AppConfig.FilePath}\narchive : {probe.HomeworkArchive.Count}\n" +
				$"nom : {probe.StudentName}\ndevoirs cochés : {probe.HomeworkDone.Count}\n");
			Application.Current.Shutdown();
			return;
		}
		if (e.Args.Length >= 3 && e.Args[0] == "--homework-match-check")
		{
			_snapshotMode = true;
			RunHomeworkMatchCheckAsync(e.Args[1], string.Join(' ', e.Args.Skip(2)));
			return;
		}
		if (e.Args.Length >= 2 && e.Args[0] == "--homework-write-check")
		{
			_snapshotMode = true;
			RunHomeworkWriteCheckAsync(e.Args[1]);
			return;
		}
		if (e.Args.Length >= 3 && e.Args[0] == "--board-gate")
		{
			// Vérifie la porte du tableau sans appeler aucun modèle.
			_snapshotMode = true;
			string phrase = string.Join(' ', e.Args.Skip(2));
			File.WriteAllText(e.Args[1], $"« {phrase} » → tableau {Jarvis.Core.ChatService.WantsBoard(phrase)}, explication {Jarvis.Core.ChatService.WantsExplanation(phrase)}\n");
			Application.Current.Shutdown();
			return;
		}
		if (e.Args.Length >= 3 && e.Args[0] == "--edge-render")
		{
			_snapshotMode = true;
			RunEdgeRenderAsync(e.Args[1], e.Args[2]);
			return;
		}
		if (e.Args.Length >= 2 && e.Args[0] == "--moodle-check")
		{
			_snapshotMode = true;
			RunMoodleCheckAsync(e.Args[1]);
			return;
		}
		if (e.Args.Length >= 3 && e.Args[0] == "--school-brief")
		{
			_snapshotMode = true;
			RunSchoolBriefAsync(e.Args[1], e.Args[2]);
			return;
		}
		if (e.Args.Length >= 3 && e.Args[0] == "--wake-probe")
		{
			_snapshotMode = true;
			RunWakeProbe(e.Args[1], e.Args[2]);
			return;
		}
		if (e.Args.Length >= 1 && e.Args[0] == "--ent-login")
		{
			_snapshotMode = true;
			EntAuth auth = new EntAuth(AppConfig.Load(), new SecretStore());
			new EntLoginWindow(auth).Show();
			return;
		}
		bool flag = e.Args.Contains("--test-profile");
		if (flag)
		{
			string environmentVariable = Environment.GetEnvironmentVariable("JARVIS_DATA_DIR");
			if (string.IsNullOrWhiteSpace(environmentVariable))
			{
				MessageBox.Show("Le mode de test exige un dossier temporaire via JARVIS_DATA_DIR.", "Jarvis — test isolé", MessageBoxButton.OK, MessageBoxImage.Hand);
				Shutdown();
				return;
			}
		}
		_mutex = new Mutex(initiallyOwned: true, flag ? ("Jarvis.Desktop.SingleInstance.Test." + Environment.ProcessId) : "Jarvis.Desktop.SingleInstance", out var createdNew);
		if (!createdNew)
		{
			Shutdown();
			return;
		}
		DispatcherUnhandledExceptionEventHandler val = _003C_003Ec._003C_003E9__37_0;
		if (val == null)
		{
			DispatcherUnhandledExceptionEventHandler val2 = (object _, DispatcherUnhandledExceptionEventArgs args) =>
			{
				args.Handled = true;
				MessageBox.Show(args.Exception.Message, "Jarvis", MessageBoxButton.OK, MessageBoxImage.Exclamation);
			};
			_003C_003Ec._003C_003E9__37_0 = val2;
			val = val2;
		}
		DispatcherUnhandledException += val;
		_config = AppConfig.Load();
		_secrets = new SecretStore();
		_voice = new Voice(_config, _secrets);
		_ent = new EntService(_config, _secrets);
		_moodle = new MoodleClient(_config, _secrets);
		_school = new SchoolContext(_ent, _moodle);
		_brain = new Brain(_ent, _moodle);
		_skills = new Skills();
		McpSettings.EnsureFile();
		_mcp = new McpHost(McpSettings.Load());
		_mcp.StartAsync();
		ComputerTools.Confirm = (string title, string detail) => ((DispatcherObject)this).Dispatcher.Invoke<bool>((Func<bool>)(() => MessageBox.Show(detail, "Jarvis — " + title, MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes));
		_chat = new ChatService(_config, _secrets, _voice, _school, _brain, new ToolBox(_ent, _moodle, _brain, _config, _skills, _mcp), _skills);
		SyncBrainAsync();
		DispatcherTimer val3 = new DispatcherTimer
		{
			Interval = TimeSpan.FromMinutes(30L)
		};
		val3.Tick += async (object? _, EventArgs _) =>
		{
			await SyncBrainAsync();
		};
		val3.Start();
		_wake = new WakeWord(_config);
		_wake.Detected += () =>
		{
			((DispatcherObject)this).Dispatcher.BeginInvoke((Delegate)new Action(OnWakeDetected), Array.Empty<object>());
		};
		BargeIn.Sensitivity = _config.Voice.BargeSensitivity;
		_bargeIn = new BargeIn();
		_bargeIn.Spoken += () =>
		{
			((DispatcherObject)this).Dispatcher.BeginInvoke((Delegate)new Action(OnBargeIn), Array.Empty<object>());
		};
		_voice.SpeakingChanged += (bool speaking) =>
		{
			((DispatcherObject)this).Dispatcher.BeginInvoke((Delegate)(Action)(() =>
			{
				OnVoiceSpeaking(speaking);
			}), Array.Empty<object>());
		};
		_voice.ErrorChanged += () =>
		{
			((DispatcherObject)this).Dispatcher.BeginInvoke((Delegate)(Action)(() =>
			{
				if (_voice.LastError.Length != 0 && !(_voice.LastError == _lastVoiceError))
				{
					_lastVoiceError = _voice.LastError;
					ShowBubble(_voice.LastError);
				}
			}), Array.Empty<object>());
		};
		if (_auraLive != null)
		{
			_config.SetupCompleted = true;
		}
		if (!_config.SetupCompleted)
		{
			SetupWindow setupWindow = new SetupWindow(_config, _secrets, _ent, OpenEntLogin, () =>
			{
			});
			setupWindow.ShowDialog();
		}
		_chat.BusyChanged += (bool busy) =>
		{
			((DispatcherObject)this).Dispatcher.Invoke((Action)(() =>
			{
				Microphone? mic = _mic;
				if (mic == null || !mic.IsRecording)
				{
					if (busy)
					{
						_orb.SetState(OrbState.Thinking);
					}
					else if (!_voice.IsSpeaking)
					{
						_orb.SetState(OrbState.Idle);
					}
				}
			}));
		};
		_chat.SpeakingChanged += (bool speaking) =>
		{
			((DispatcherObject)this).Dispatcher.Invoke((Action)(() =>
			{
				_orb.SetState(speaking ? OrbState.Talking : (_chat.IsBusy ? OrbState.Thinking : OrbState.Idle));
			}));
		};
		_main = new MainWindow(_config, _secrets, _voice, _chat, new RevisionStore(), _ent, ToggleMic, ApplyAppearance, OpenEntLogin, UpdateHotkey, _wake, SetWakeEnabled, _mcp);
		HotkeyChanged += _main.RefreshHotkeyDisplay;
		_orb = new OrbWindow(_config, OpenMain, OpenSettings, ToggleMic, Quit, SetFocus, OpenBoardHint);
		_orb.ShowInTaskbar = flag;
		_orb.SourceInitialized += (object? _, EventArgs _) =>
		{
			RegisterHotkey();
		};
		_orb.Show();
		DesktopSignals.Began += (DesktopActivity activity) =>
		{
			((DispatcherObject)this).Dispatcher.BeginInvoke((Delegate)(Action)(() =>
			{
				if (!_snapshotMode && _config.Ui.Aura)
				{
					(_aura ?? (_aura = new DesktopOverlay())).Flash(activity);
				}
			}), Array.Empty<object>());
		};
		DesktopSignals.Clicked += (int x, int y) =>
		{
			((DispatcherObject)this).Dispatcher.BeginInvoke((Delegate)(Action)(() =>
			{
				if (!_snapshotMode && _config.Ui.Aura)
				{
					(_aura ?? (_aura = new DesktopOverlay())).Pulse(x, y);
				}
			}), Array.Empty<object>());
		};
		Board.Show = (BoardScene script) => ((DispatcherObject)this).Dispatcher.Invoke<string>((Func<string>)(() => ShowBoard(script)));
		if (_auraLive != null)
		{
			((DispatcherObject)this).Dispatcher.BeginInvoke((Delegate)(Action)(() =>
			{
				RunAuraLiveAsync(_auraLive);
			}), Array.Empty<object>());
		}
		_chat.Messages.CollectionChanged += OnMessageAdded;
		DispatcherTimer val4 = new DispatcherTimer
		{
			Interval = TimeSpan.FromMinutes(30L)
		};
		val4.Tick += (object? _, EventArgs _) =>
		{
			CheckReminders();
		};
		val4.Start();
		((DispatcherObject)this).Dispatcher.BeginInvoke((Delegate)new Action(CheckReminders), (DispatcherPriority)4, Array.Empty<object>());
		if (_config.Wake.Enabled)
		{
			StartWake();
		}
		_main.IsVisibleChanged += (object _, DependencyPropertyChangedEventArgs _) =>
		{
			if (_main.IsVisible)
			{
				_orb.Hide();
			}
			else
			{
				_orb.Show();
			}
		};
	}

	private Task<bool> StopWakeAsync()
	{
		return (_wake == null) ? Task.FromResult(result: true) : Task.Run(() => _wake.Stop());
	}

	private void StartWake()
	{
		if (_config.Wake.Enabled && _wake != null)
		{
			Microphone? mic = _mic;
			if (mic == null || !mic.IsRecording)
			{
				_wake.Start();
				_main?.RefreshWake();
			}
		}
	}

	private void SetWakeEnabled(bool enabled)
	{
		_config.Wake.Enabled = enabled;
		if (enabled)
		{
			StartWake();
		}
		else
		{
			Task.Run(() => _wake?.Stop());
		}
		_main?.RefreshWake();
	}

	private void RestOrb()
	{
		if (_voice.IsSpeaking)
		{
			_orb.SetState(OrbState.Talking);
		}
		else if (_chat.IsBusy)
		{
			_orb.SetState(OrbState.Thinking);
		}
		else
		{
			_orb.SetState(OrbState.Idle);
		}
	}

	private async void OnVoiceSpeaking(bool speaking)
	{
		if (speaking)
		{
			await StopWakeAsync();
			if (_voice.IsSpeaking)
			{
				_bargeIn?.Start();
			}
		}
		else
		{
			_bargeIn?.Stop();
			ScheduleWakeResume();
		}
	}

	private async void OnBargeIn()
	{
		_bargeIn?.Stop();
		_voice.Stop();
		if (!_transcribing && !(_mic?.IsRecording ?? false))
		{
			await ListenAsync();
		}
	}

	private void ResumeWake()
	{
		if (_config.Wake.Enabled && _wake != null)
		{
			Microphone? mic = _mic;
			if ((mic == null || !mic.IsRecording) && !_voice.IsSpeaking)
			{
				StartWake();
				_main?.RefreshWake();
			}
		}
	}

	private void ScheduleWakeResume()
	{
		if (_config.Wake.Enabled && _wake != null && !_voice.IsSpeaking)
		{
			Task.Delay(1200).ContinueWith((Task _) => ((DispatcherObject)this).Dispatcher.BeginInvoke((Delegate)new Action(ResumeWake), Array.Empty<object>()));
		}
	}

	private async void OnWakeDetected()
	{
		if (!_transcribing && !(_mic?.IsRecording ?? false))
		{
			await ListenAsync();
		}
	}

	private async Task ListenAsync()
	{
		if (_transcribing)
		{
			return;
		}
		if (!_config.Voice.Live)
		{
			_transcribing = true;
			try
			{
				if (!(await StopWakeAsync()) || (_wake?.Running ?? false))
				{
					_chat.PostSystem("Le micro de l'écoute en fond n'a pas pu être libéré. Réessaie dans un instant.");
					return;
				}
				if (_mic == null)
				{
					_mic = new Microphone();
				}
				_orb.SetState(OrbState.Listening);
				_main.NotifyMic(listening: true);
				_mic.Start();
				await _mic.RecordUntilSilenceAsync(TimeSpan.FromSeconds(12L), TimeSpan.FromSeconds(1.3));
				_orb.SetState(OrbState.Thinking);
				_main.NotifyMic(listening: false);
				string text = await _mic.StopAndTranscribeAsync(_secrets.Get("groq"));
				if (string.IsNullOrWhiteSpace(text))
				{
					_chat.PostSystem("Je n'ai rien entendu. Réessaie en parlant un peu plus près du micro.");
				}
				else
				{
					await _main.SendAsync(text, open: false);
				}
				return;
			}
			catch (Exception ex)
			{
				Exception ex2 = ex;
				_chat.PostSystem(ex2.Message);
				return;
			}
			finally
			{
				_transcribing = false;
				_main.NotifyMic(listening: false);
				RestOrb();
				ScheduleWakeResume();
			}
		}
	}

	private void OpenMain()
	{
		_bubble?.Hide();
		_main.ShowChat();
	}

	private void OnMessageAdded(object? sender, NotifyCollectionChangedEventArgs e)
	{
		if (e.Action != NotifyCollectionChangedAction.Add || e.NewItems == null || _main.IsVisible)
		{
			return;
		}
		foreach (ChatMessage newItem in e.NewItems)
		{
			if (newItem.Role == "assistant" && newItem.Text.Length > 0)
			{
				ShowBubble(newItem.Text);
			}
		}
	}

	private void ShowBubble(string text)
	{
		//IL_0042: Unknown result type (might be due to invalid IL or missing references)
		//IL_004d: Unknown result type (might be due to invalid IL or missing references)
		if (_orb != null && _orb.IsVisible)
		{
			if (_bubble == null)
			{
				_bubble = CreateBubble();
			}
			_bubble.ShowText(text, _orb.ScreenBounds, _orb.MonitorArea);
		}
	}

	private BubbleWindow CreateBubble()
	{
		BubbleWindow bubbleWindow = new BubbleWindow();
		bubbleWindow.OpenRequested += OpenMain;
		return bubbleWindow;
	}

	private void SetFocus(bool on)
	{
		//IL_006c: Unknown result type (might be due to invalid IL or missing references)
		//IL_0071: Unknown result type (might be due to invalid IL or missing references)
		//IL_0084: Expected Obj, but got Unknown
		DispatcherTimer? focusTimer = _focusTimer;
		if (focusTimer != null)
		{
			focusTimer.Stop();
		}
		_focusTimer = null;
		if (!on)
		{
			_orb.SetProgress(-1.0);
			return;
		}
		_focusEnd = DateTime.Now.AddMinutes(25.0);
		_orb.SetProgress(1.0);
		_focusTimer = new DispatcherTimer
		{
			Interval = TimeSpan.FromSeconds(1L)
		};
		_focusTimer.Tick += (object? _, EventArgs _) =>
		{
			double totalSeconds = (_focusEnd - DateTime.Now).TotalSeconds;
			if (totalSeconds <= 0.0)
			{
				SetFocus(on: false);
				SystemSounds.Asterisk.Play();
				ShowBubble("C'est l'heure de la pause.");
			}
			else
			{
				_orb.SetProgress(totalSeconds / 1500.0);
			}
		};
		_focusTimer.Start();
	}

	private async void CheckReminders()
	{
		if (_ent == null || !_ent.Connected || _lastReminder == DateTime.Today)
		{
			return;
		}
		try
		{
			IReadOnlyList<EntHomework> items = await _ent.HomeworkAsync(7);
			List<(EntHomework Item, DateTimeOffset Due)> urgent = new List<(EntHomework, DateTimeOffset)>();
			DateTimeOffset due2 = default;
			foreach (EntHomework item in items)
			{
				int num;
				if (!item.Done)
				{
					DateTimeOffset? due = item.Due;
					if (due.HasValue)
					{
						due2 = due.GetValueOrDefault();
						num = ((due2.ToLocalTime().Date <= DateTime.Today.AddDays(1.0)) ? 1 : 0);
						goto IL_017e;
					}
				}
				num = 0;
				goto IL_017e;
				IL_017e:
				if (num != 0)
				{
					urgent.Add((item, due2));
				}
			}
			if (urgent.Count != 0)
			{
				_lastReminder = DateTime.Today;
				string body = string.Join(Environment.NewLine, urgent.Take(3).Select(((EntHomework Item, DateTimeOffset Due) tuple) =>
				{
					string value = ((tuple.Due.ToLocalTime().Date == DateTime.Today) ? "aujourd'hui" : "demain");
					return $"• {tuple.Item.Subject} — {tuple.Item.Title} ({value})";
				}));
				ReminderWindow toast = new ReminderWindow();
				toast.OpenRequested += OpenMain;
				toast.ShowReminder((urgent.Count == 1) ? "Un devoir à rendre" : "Des devoirs à rendre", body);
			}
		}
		catch (Exception)
		{
		}
	}

	private void OpenSettings()
	{
		_main.ShowSettings();
	}

	private void OpenEntLogin()
	{
		EntLoginWindow entLoginWindow = new EntLoginWindow(_ent.Auth);
		MainWindow main = _main;
		entLoginWindow.Owner = ((main != null && main.IsVisible) ? _main : null);
		EntLoginWindow entLoginWindow2 = entLoginWindow;
		if (entLoginWindow2.ShowDialog() == true && entLoginWindow2.Profile != null)
		{
			_ent.AcceptLogin(entLoginWindow2.Profile);
			_main?.OnEntConnected();
		}
	}

	private void ApplyAppearance()
	{
		_orb.ApplyLook();
		_main.ApplyLook();
		_main.RefreshProvider();
	}

	private void RegisterHotkey()
	{
		nint handle = new WindowInteropHelper(_orb).Handle;
		_hotkeySource = HwndSource.FromHwnd(handle);
		_hotkeySource?.AddHook(HotkeyHook);
		if (!TryRegisterConfiguredHotkey())
		{
			_chat.PostSystem("Le raccourci configuré est indisponible. Choisis-en un autre dans les réglages.");
		}
	}

	private bool TryRegisterConfiguredHotkey()
	{
		return _hotkeySource != null && RegisterHotKey(_hotkeySource.Handle, 1, _config.Hotkey.Modifiers, _config.Hotkey.Key);
	}

	public bool UpdateHotkey(uint modifiers, uint key)
	{
		uint modifiers2 = _config.Hotkey.Modifiers;
		uint key2 = _config.Hotkey.Key;
		if (modifiers == modifiers2 && key == key2)
		{
			return true;
		}
		if (_hotkeySource == null)
		{
			return false;
		}
		nint handle = _hotkeySource.Handle;
		if (!RegisterHotKey(handle, 2, modifiers, key))
		{
			_chat.PostSystem("Ce raccourci est déjà utilisé par Windows ou une autre application. Choisis-en un autre dans les réglages.");
			return false;
		}
		bool flag = UnregisterHotKey(handle, 1);
		bool flag2 = flag && RegisterHotKey(handle, 1, modifiers, key);
		UnregisterHotKey(handle, 2);
		if (!flag2)
		{
			if (flag)
			{
				TryRegisterConfiguredHotkey();
			}
			_config.Hotkey.Modifiers = modifiers2;
			_config.Hotkey.Key = key2;
			return false;
		}
		_config.Hotkey.Modifiers = modifiers;
		_config.Hotkey.Key = key;
		_config.Save();
		HotkeyChanged?.Invoke();
		return true;
	}

	private nint HotkeyHook(nint hwnd, int msg, nint wParam, nint lParam, ref bool handled)
	{
		if (msg == 786 && ((IntPtr)wParam).ToInt32() == 1)
		{
			handled = true;
			ToggleMic();
		}
		return IntPtr.Zero;
	}

	private async void ToggleMic()
	{
		if (_transcribing)
		{
			return;
		}
		if (!_config.Voice.Live)
		{
			if (_mic == null)
			{
				_mic = new Microphone();
			}
			if (!_mic.IsRecording)
			{
				try
				{
					if (!(await StopWakeAsync()))
					{
						_chat.PostSystem("Le micro de l'écoute en fond n'a pas pu être libéré. Réessaie dans un instant.");
					}
					else
					{
						_mic.Start();
						_orb.SetState(OrbState.Listening);
						_main.NotifyMic(listening: true);
						_main.ShowChat();
					}
					return;
				}
				catch (Exception ex)
				{
					_chat.PostSystem("Le micro ne répond pas : " + ex.Message);
					return;
				}
			}
			_transcribing = true;
			_orb.SetState(OrbState.Thinking);
			_main.NotifyMic(listening: false);
			try
			{
				string text = await _mic.StopAndTranscribeAsync(_secrets.Get("groq"));
				if (string.IsNullOrWhiteSpace(text))
				{
					_chat.PostSystem("Je n'ai rien entendu. Réessaie en parlant un peu plus près du micro.");
				}
				else
				{
					await _main.SendAsync(text);
				}
				return;
			}
			catch (Exception ex2)
			{
				Exception ex3 = ex2;
				_chat.PostSystem(ex3.Message);
				return;
			}
			finally
			{
				_transcribing = false;
				RestOrb();
				ScheduleWakeResume();
			}
		}
	}

	private void Quit()
	{
		try
		{
			if (_hotkeySource != null)
			{
				UnregisterHotKey(_hotkeySource.Handle, 1);
				UnregisterHotKey(_hotkeySource.Handle, 2);
				_hotkeySource.RemoveHook(HotkeyHook);
			}
			_wake?.Stop();
			_bargeIn?.Stop();
			_mic?.Dispose();
			_mcp?.Dispose();
			_voice.Dispose();
			DispatcherTimer? focusTimer = _focusTimer;
			if (focusTimer != null)
			{
				focusTimer.Stop();
			}
			_bubble?.Close();
			_main.AllowClose();
			_main.Close();
			_orb.Close();
		}
		finally
		{
			Shutdown();
		}
	}

	protected override void OnExit(ExitEventArgs e)
	{
		if (!_snapshotMode)
		{
			_wake?.Dispose();
			_bargeIn?.Dispose();
			_mic?.Dispose();
			_mcp?.Dispose();
			_voice.Dispose();
		}
		_mutex?.Dispose();
		base.OnExit(e);
	}

	private async void RunEntCheckAsync(string path)
	{
		StringBuilder report = new StringBuilder();
		StringBuilder stringBuilder = report;
		StringBuilder stringBuilder2 = stringBuilder;
		StringBuilder.AppendInterpolatedStringHandler handler = new StringBuilder.AppendInterpolatedStringHandler(25, 1, stringBuilder);
		handler.AppendLiteral("Jarvis — contrôle ENT du ");
		handler.AppendFormatted(DateTime.Now, "dd/MM/yyyy à HH:mm");
		stringBuilder2.AppendLine(ref handler);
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
				stringBuilder = report;
				StringBuilder stringBuilder3 = stringBuilder;
				handler = new StringBuilder.AppendInterpolatedStringHandler(15, 3, stringBuilder);
				handler.AppendLiteral("Profil : ");
				handler.AppendFormatted(profile.DisplayName);
				handler.AppendLiteral(" · ");
				handler.AppendFormatted(profile.ClassName);
				handler.AppendLiteral(" · ");
				handler.AppendFormatted(profile.SchoolName);
				stringBuilder3.AppendLine(ref handler);
				stringBuilder = report;
				StringBuilder stringBuilder4 = stringBuilder;
				handler = new StringBuilder.AppendInterpolatedStringHandler(39, 2, stringBuilder);
				handler.AppendLiteral("Identifiant élève : ");
				handler.AppendFormatted(profile.StudentId);
				handler.AppendLiteral(" · établissement : ");
				handler.AppendFormatted(config.Ent.SchoolId);
				stringBuilder4.AppendLine(ref handler);
				IReadOnlyList<EntDay> days = await service.WeekAsync(DateTime.Today, force: true);
				stringBuilder = report;
				StringBuilder stringBuilder5 = stringBuilder;
				handler = new StringBuilder.AppendInterpolatedStringHandler(25, 2, stringBuilder);
				handler.AppendLiteral("Agenda : ");
				handler.AppendFormatted(days.Count);
				handler.AppendLiteral(" jour(s), ");
				handler.AppendFormatted(days.Sum((EntDay entDay) => entDay.Lessons.Count));
				handler.AppendLiteral(" cours");
				stringBuilder5.AppendLine(ref handler);
				foreach (EntDay day in days)
				{
					string lessons = ((day.Lessons.Count == 0) ? "—" : string.Join(" | ", day.Lessons.Select((EntLesson lesson) => $"{lesson.Start:HH:mm} {lesson.Subject}" + (lesson.Canceled ? " (annulé)" : ""))));
					stringBuilder = report;
					StringBuilder stringBuilder6 = stringBuilder;
					handler = new StringBuilder.AppendInterpolatedStringHandler(5, 2, stringBuilder);
					handler.AppendLiteral("  ");
					handler.AppendFormatted(day.Date, "ddd dd/MM");
					handler.AppendLiteral(" : ");
					handler.AppendFormatted(lessons);
					stringBuilder6.AppendLine(ref handler);
				}
				IReadOnlyList<EntHomework> homework = await service.HomeworkAsync(21, force: true);
				stringBuilder = report;
				StringBuilder stringBuilder7 = stringBuilder;
				handler = new StringBuilder.AppendInterpolatedStringHandler(37, 1, stringBuilder);
				handler.AppendLiteral("Cahier de textes : ");
				handler.AppendFormatted(homework.Count);
				handler.AppendLiteral(" devoir(s) à venir");
				stringBuilder7.AppendLine(ref handler);
				foreach (EntHomework item in homework)
				{
					stringBuilder = report;
					StringBuilder stringBuilder8 = stringBuilder;
					handler = new StringBuilder.AppendInterpolatedStringHandler(16, 4, stringBuilder);
					handler.AppendLiteral("  [");
					handler.AppendFormatted(item.Due, "ddd dd/MM");
					handler.AppendLiteral("] ");
					handler.AppendFormatted(item.Subject);
					handler.AppendLiteral(" — ");
					handler.AppendFormatted(item.Title);
					handler.AppendLiteral(" (");
					handler.AppendFormatted(item.Text.Length);
					handler.AppendLiteral(" car.)");
					stringBuilder8.AppendLine(ref handler);
				}
			}
		}
		catch (Exception ex)
		{
			Exception ex2 = ex;
			report.AppendLine("Erreur : " + ex2.Message);
		}
		try
		{
			File.WriteAllText(path, report.ToString());
		}
		catch (Exception ex3) when ((ex3 is IOException || ex3 is UnauthorizedAccessException) ? true : false)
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
			SystemVoice voice = SystemVoices.Pick(config.Voice.VoiceName);
			report = $"voix : {voice?.Label ?? "aucune"}\noctets : {wav.Length}\n";
		}
		catch (Exception ex)
		{
			Exception ex2 = ex;
			report = "Erreur : " + ex2.Message;
		}
		try
		{
			File.WriteAllText(path + ".txt", report);
		}
		catch (Exception ex3) when ((ex3 is IOException || ex3 is UnauthorizedAccessException) ? true : false)
		{
		}
		Application.Current.Shutdown();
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
			Exception ex2 = ex;
			report = "Erreur : " + ex2.Message + "\n\n" + EdgeTts.LastRequest;
		}
		try
		{
			File.WriteAllText(path + ".txt", report);
		}
		catch (Exception ex3) when ((ex3 is IOException || ex3 is UnauthorizedAccessException) ? true : false)
		{
		}
		Application.Current.Shutdown();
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
			Exception ex2 = ex;
			report = "Erreur : " + ex2.Message;
		}
		File.WriteAllText(path, report);
		Application.Current.Shutdown();
	}

	private async void RunUiTestAsync(string path)
	{
		StringBuilder report = new StringBuilder();
		HashSet<int> before = new HashSet<int>(from p in Process.GetProcessesByName("notepad")
			select p.Id);
		Process launched = null;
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
			Exception ex2 = ex;
			report.AppendLine("Erreur du test : " + ex2.Message);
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
				catch (Exception)
				{
				}
				process.Dispose();
			}
			launched?.Dispose();
		}
		File.WriteAllText(path, report.ToString());
		Application.Current.Shutdown();
	}

	/// <summary>
	/// Vérification de développement : valide le droit d'écriture sur le cahier
	/// de textes sans changer l'état visible. On renvoie done=false sur un devoir
	/// déjà non fait : l'ENT reçoit un vrai PATCH, mais rien ne bouge pour l'élève.
	/// </summary>
	/// <summary>
	/// Vérification de développement : montre quel devoir serait choisi pour
	/// une phrase, sans rien cocher ni écrire dans l'ENT.
	/// </summary>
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
		StringBuilder stringBuilder = report;
		StringBuilder stringBuilder2 = stringBuilder;
		StringBuilder.AppendInterpolatedStringHandler handler = new StringBuilder.AppendInterpolatedStringHandler(45, 3, stringBuilder);
		handler.AppendLiteral("porte outils : école=");
		handler.AppendFormatted(SchoolContext.Wants(question));
		handler.AppendLiteral(", ");
		handler.AppendLiteral("tableau=");
		handler.AppendFormatted(ChatService.WantsBoard(question));
		handler.AppendLiteral(", ");
		handler.AppendLiteral("explication=");
		handler.AppendFormatted(ChatService.WantsExplanation(question));
		stringBuilder2.AppendLine(ref handler);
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
				stringBuilder = report;
				StringBuilder stringBuilder3 = stringBuilder;
				handler = new StringBuilder.AppendInterpolatedStringHandler(3, 2, stringBuilder);
				handler.AppendLiteral("  ");
				handler.AppendFormatted(call.Name);
				handler.AppendLiteral(" ");
				handler.AppendFormatted(arguments);
				stringBuilder3.AppendLine(ref handler);
				if (call.Name == "tableau")
				{
					File.WriteAllText(path + ".json", call.Arguments);
				}
			}
		}
		catch (Exception ex)
		{
			Exception ex2 = ex;
			report.AppendLine("échec : " + ex2.Message);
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
			StringBuilder stringBuilder = report;
			StringBuilder stringBuilder2 = stringBuilder;
			StringBuilder.AppendInterpolatedStringHandler handler = new StringBuilder.AppendInterpolatedStringHandler(25, 2, stringBuilder);
			handler.AppendLiteral("flux : ");
			handler.AppendFormatted(watch.ElapsedMilliseconds);
			handler.AppendLiteral(" ms · fournisseur ");
			handler.AppendFormatted(client.ProviderLabel);
			stringBuilder2.AppendLine(ref handler);
			report.AppendLine("réponse : " + answer.Trim());
		}
		catch (Exception ex)
		{
			Exception ex2 = ex;
			StringBuilder stringBuilder = report;
			StringBuilder stringBuilder3 = stringBuilder;
			StringBuilder.AppendInterpolatedStringHandler handler = new StringBuilder.AppendInterpolatedStringHandler(15, 2, stringBuilder);
			handler.AppendLiteral("échec en ");
			handler.AppendFormatted(watch.ElapsedMilliseconds);
			handler.AppendLiteral(" ms : ");
			handler.AppendFormatted(ex2.Message);
			stringBuilder3.AppendLine(ref handler);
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
		StringBuilder stringBuilder = report;
		StringBuilder stringBuilder2 = stringBuilder;
		StringBuilder.AppendInterpolatedStringHandler handler = new StringBuilder.AppendInterpolatedStringHandler(31, 2, stringBuilder);
		handler.AppendLiteral("après échec : prêt=");
		handler.AppendFormatted(LlmHealth.Ready("probe"));
		handler.AppendLiteral(", ");
		handler.AppendLiteral("attente=");
		handler.AppendFormatted(LlmHealth.Wait("probe").TotalSeconds, "0.0");
		handler.AppendLiteral(" s");
		stringBuilder2.AppendLine(ref handler);
		await Task.Delay(2200);
		stringBuilder = report;
		StringBuilder stringBuilder3 = stringBuilder;
		handler = new StringBuilder.AppendInterpolatedStringHandler(19, 1, stringBuilder);
		handler.AppendLiteral("après 2,2 s : prêt=");
		handler.AppendFormatted(LlmHealth.Ready("probe"));
		stringBuilder3.AppendLine(ref handler);
		LlmHealth.Ok("probe");
		stringBuilder = report;
		StringBuilder stringBuilder4 = stringBuilder;
		handler = new StringBuilder.AppendInterpolatedStringHandler(20, 1, stringBuilder);
		handler.AppendLiteral("après succès : prêt=");
		handler.AppendFormatted(LlmHealth.Ready("probe"));
		stringBuilder4.AppendLine(ref handler);
		AppConfig config = AppConfig.Load();
		config.Llm.Order = new List<string>(1) { "ollama" };
		config.Llm.Models["ollama"] = "qwen2.5:0.5b";
		LlmClient client = new LlmClient(config, new SecretStore());
		Stopwatch watch = Stopwatch.StartNew();
		try
		{
			string answer = await client.CompleteAsync(new[] { new ChatMessage("user", "Bonjour") }, "Réponds en un mot.");
			stringBuilder = report;
			StringBuilder stringBuilder5 = stringBuilder;
			handler = new StringBuilder.AppendInterpolatedStringHandler(29, 2, stringBuilder);
			handler.AppendLiteral("local : réponse en ");
			handler.AppendFormatted(watch.ElapsedMilliseconds);
			handler.AppendLiteral(" ms — « ");
			handler.AppendFormatted(answer);
			handler.AppendLiteral(" »");
			stringBuilder5.AppendLine(ref handler);
		}
		catch (Exception ex)
		{
			Exception ex2 = ex;
			stringBuilder = report;
			StringBuilder stringBuilder6 = stringBuilder;
			handler = new StringBuilder.AppendInterpolatedStringHandler(30, 2, stringBuilder);
			handler.AppendLiteral("local absent : échec en ");
			handler.AppendFormatted(watch.ElapsedMilliseconds);
			handler.AppendLiteral(" ms — ");
			handler.AppendFormatted(ex2.Message);
			stringBuilder6.AppendLine(ref handler);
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
		StringBuilder stringBuilder = report;
		StringBuilder stringBuilder2 = stringBuilder;
		StringBuilder.AppendInterpolatedStringHandler handler = new StringBuilder.AppendInterpolatedStringHandler(32, 2, stringBuilder);
		handler.AppendLiteral("Jarvis ");
		handler.AppendFormatted(typeof(App).Assembly.GetName().Version);
		handler.AppendLiteral(" — contrôle fournisseurs ");
		handler.AppendFormatted(DateTime.Now, "dd/MM/yyyy HH:mm");
		stringBuilder2.AppendLine(ref handler);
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
					stringBuilder = report;
					StringBuilder stringBuilder3 = stringBuilder;
					handler = new StringBuilder.AppendInterpolatedStringHandler(8, 2, stringBuilder);
					handler.AppendLiteral("  HTTP ");
					handler.AppendFormatted((int)response.StatusCode);
					handler.AppendLiteral(" ");
					handler.AppendFormatted(Head(body));
					stringBuilder3.AppendLine(ref handler);
				}
			}
			catch (Exception ex)
			{
				Exception ex2 = ex;
				report.AppendLine("  Erreur : " + ex2.Message);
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
			StringBuilder stringBuilder4 = report;
			string text = $"  max_tokens {budget} : ";
			stringBuilder4.AppendLine(text + await ProbeJarvisAsync(http, "https://api.groq.com/openai/v1/chat/completions", groq, config.Llm.Models.GetValueOrDefault("groq", "openai/gpt-oss-120b"), budget));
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
			StringBuilder.AppendInterpolatedStringHandler handler = new StringBuilder.AppendInterpolatedStringHandler(2, 1, report);
			handler.AppendLiteral("  ");
			handler.AppendFormatted(model);
			report.AppendLine(ref handler);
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
					string line = await reader.ReadLineAsync();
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
							goto IL_08d0;
						}
						IL_08d0:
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
		catch (Exception ex2)
		{
			Exception ex3 = ex2;
			return "Erreur : " + ex3.Message;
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
					string line = await reader.ReadLineAsync();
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
							goto IL_0646;
						}
						IL_0646:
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
		catch (Exception ex2)
		{
			Exception ex3 = ex2;
			return "Erreur : " + ex3.Message;
		}
	}

	private static string Head(string text)
	{
		string text2 = text.Replace("\r", " ").Replace("\n", " ").Trim();
		return (text2.Length <= 160) ? text2 : (text2.Substring(0, 160) + "…");
	}

	private static void RunSkillsCheck(string question, string path)
	{
		StringBuilder stringBuilder = new StringBuilder();
		try
		{
			Skills skills = new Skills();
			stringBuilder.AppendLine("Dossier : " + Skills.Folder);
			StringBuilder stringBuilder2 = stringBuilder;
			StringBuilder stringBuilder3 = stringBuilder2;
			StringBuilder.AppendInterpolatedStringHandler handler = new StringBuilder.AppendInterpolatedStringHandler(14, 1, stringBuilder2);
			handler.AppendLiteral("Compétences : ");
			handler.AppendFormatted(skills.All.Count);
			stringBuilder3.AppendLine(ref handler);
			stringBuilder.AppendLine(skills.Describe());
			IReadOnlyList<Skill> readOnlyList = skills.Match(question);
			stringBuilder.AppendLine();
			stringBuilder.AppendLine("Question : " + question);
			stringBuilder.AppendLine("Retenues : " + ((readOnlyList.Count == 0) ? "aucune" : string.Join(", ", readOnlyList.Select((Skill skill) => skill.Name))));
			string text = skills.PromptFor(question);
			stringBuilder2 = stringBuilder;
			StringBuilder stringBuilder4 = stringBuilder2;
			handler = new StringBuilder.AppendInterpolatedStringHandler(36, 1, stringBuilder2);
			handler.AppendLiteral("Texte ajouté au prompt : ");
			handler.AppendFormatted(text.Length);
			handler.AppendLiteral(" caractères");
			stringBuilder4.AppendLine(ref handler);
			stringBuilder.AppendLine(text);
		}
		catch (Exception ex)
		{
			stringBuilder.AppendLine("Erreur : " + ex.Message);
		}
		File.WriteAllText(path, stringBuilder.ToString());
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
			StringBuilder stringBuilder = report;
			stringBuilder.AppendLine(await mcp.RefreshAsync());
			StringBuilder stringBuilder2 = report;
			StringBuilder stringBuilder3 = stringBuilder2;
			StringBuilder.AppendInterpolatedStringHandler handler = new StringBuilder.AppendInterpolatedStringHandler(17, 1, stringBuilder2);
			handler.AppendLiteral("Outils exposés : ");
			handler.AppendFormatted(mcp.Tools.Count);
			stringBuilder3.AppendLine(ref handler);
			foreach (McpHost.McpTool tool in mcp.Tools)
			{
				stringBuilder2 = report;
				StringBuilder stringBuilder4 = stringBuilder2;
				handler = new StringBuilder.AppendInterpolatedStringHandler(11, 4, stringBuilder2);
				handler.AppendLiteral("- ");
				handler.AppendFormatted(tool.ToolName);
				handler.AppendLiteral(" (");
				handler.AppendFormatted(tool.Server);
				handler.AppendLiteral(" → ");
				handler.AppendFormatted(tool.Name);
				handler.AppendLiteral(") : ");
				handler.AppendFormatted(tool.Description);
				stringBuilder4.AppendLine(ref handler);
			}
			ToolBox tools = new ToolBox(ent, moodle, brain, config, skills, mcp);
			stringBuilder2 = report;
			StringBuilder stringBuilder5 = stringBuilder2;
			handler = new StringBuilder.AppendInterpolatedStringHandler(31, 1, stringBuilder2);
			handler.AppendLiteral("Schéma contrôle actif : ");
			handler.AppendFormatted(CountTools(tools.ToolsSchema(computer: true)));
			handler.AppendLiteral(" outils");
			stringBuilder5.AppendLine(ref handler);
			stringBuilder2 = report;
			StringBuilder stringBuilder6 = stringBuilder2;
			handler = new StringBuilder.AppendInterpolatedStringHandler(31, 1, stringBuilder2);
			handler.AppendLiteral("Schéma contrôle coupé : ");
			handler.AppendFormatted(CountTools(tools.ToolsSchema(computer: false)));
			handler.AppendLiteral(" outils");
			stringBuilder6.AppendLine(ref handler);
			stringBuilder2 = report;
			StringBuilder stringBuilder7 = stringBuilder2;
			handler = new StringBuilder.AppendInterpolatedStringHandler(18, 1, stringBuilder2);
			handler.AppendLiteral("Serveurs lancés : ");
			handler.AppendFormatted(mcp.Sessions);
			stringBuilder7.AppendLine(ref handler);
			await mcp.TestAsync();
			await mcp.TestAsync();
			stringBuilder2 = report;
			StringBuilder stringBuilder8 = stringBuilder2;
			handler = new StringBuilder.AppendInterpolatedStringHandler(33, 1, stringBuilder2);
			handler.AppendLiteral("Serveurs après deux « Tester » : ");
			handler.AppendFormatted(mcp.Sessions);
			stringBuilder8.AppendLine(ref handler);
			StringBuilder stringBuilder9 = report;
			stringBuilder9.AppendLine("Compétences : " + await tools.RunAsync("competences", "{}"));
			if (mcp.Tools.Count > 0)
			{
				McpHost.McpTool first = mcp.Tools[0];
				string arguments = (first.Name.Contains("echo", StringComparison.OrdinalIgnoreCase) ? "{\"texte\":\"bonjour\"}" : "{}");
				report.AppendLine();
				stringBuilder2 = report;
				StringBuilder stringBuilder10 = stringBuilder2;
				handler = new StringBuilder.AppendInterpolatedStringHandler(14, 2, stringBuilder2);
				handler.AppendLiteral("Appel réel ");
				handler.AppendFormatted(first.ToolName);
				handler.AppendLiteral(" ");
				handler.AppendFormatted(arguments);
				handler.AppendLiteral(" :");
				stringBuilder10.AppendLine(ref handler);
				StringBuilder stringBuilder11 = report;
				stringBuilder11.AppendLine(await tools.RunAsync(first.ToolName, arguments));
				bool saved = config.Control.Enabled;
				config.Control.Enabled = false;
				report.AppendLine();
				StringBuilder stringBuilder12 = report;
				stringBuilder12.AppendLine("Même appel, contrôle coupé : " + await tools.RunAsync(first.ToolName, arguments));
				config.Control.Enabled = saved;
			}
		}
		catch (Exception ex)
		{
			Exception ex2 = ex;
			report.AppendLine("Erreur : " + ex2.Message);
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
					StringBuilder stringBuilder = report;
					StringBuilder.AppendInterpolatedStringHandler handler = new StringBuilder.AppendInterpolatedStringHandler(3, 2, stringBuilder);
					handler.AppendLiteral("- ");
					handler.AppendFormatted(call.Name);
					handler.AppendLiteral(" ");
					handler.AppendFormatted(call.Arguments);
					stringBuilder.AppendLine(ref handler);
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
			Exception ex2 = ex;
			report.AppendLine("Erreur : " + ex2.Message);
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
			StringBuilder stringBuilder = report;
			StringBuilder stringBuilder2 = stringBuilder;
			StringBuilder.AppendInterpolatedStringHandler handler = new StringBuilder.AppendInterpolatedStringHandler(9, 1, stringBuilder);
			handler.AppendLiteral("Coffre : ");
			handler.AppendFormatted(brain.Root);
			stringBuilder2.AppendLine(ref handler);
			report.AppendLine("Synchro : " + (ok ? "ok" : "échec") + ((brain.LastError.Length > 0) ? (" (" + brain.LastError + ")") : ""));
			if (Directory.Exists(brain.Root))
			{
				foreach (string file in Directory.EnumerateFiles(brain.Root, "*.md", SearchOption.AllDirectories))
				{
					stringBuilder = report;
					StringBuilder stringBuilder3 = stringBuilder;
					handler = new StringBuilder.AppendInterpolatedStringHandler(10, 2, stringBuilder);
					handler.AppendFormatted(System.IO.Path.GetRelativePath(brain.Root, file));
					handler.AppendLiteral(" — ");
					handler.AppendFormatted(new FileInfo(file).Length);
					handler.AppendLiteral(" octets");
					stringBuilder3.AppendLine(ref handler);
				}
			}
		}
		catch (Exception ex)
		{
			Exception ex2 = ex;
			report.AppendLine("Erreur : " + ex2.Message);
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

	private async Task SyncBrainAsync()
	{
		try
		{
			await _brain.SyncAsync();
		}
		catch (Exception)
		{
		}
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
				StringBuilder stringBuilder = report;
				stringBuilder.AppendLine("Site : " + await moodle.SiteNameAsync());
				IReadOnlyList<MoodleTask> tasks = await moodle.UpcomingAsync(21);
				StringBuilder stringBuilder2 = report;
				StringBuilder stringBuilder3 = stringBuilder2;
				StringBuilder.AppendInterpolatedStringHandler handler = new StringBuilder.AppendInterpolatedStringHandler(20, 1, stringBuilder2);
				handler.AppendLiteral("Échéances à venir : ");
				handler.AppendFormatted(tasks.Count);
				stringBuilder3.AppendLine(ref handler);
				foreach (MoodleTask task in tasks.Take(10))
				{
					stringBuilder2 = report;
					StringBuilder stringBuilder4 = stringBuilder2;
					handler = new StringBuilder.AppendInterpolatedStringHandler(6, 3, stringBuilder2);
					handler.AppendLiteral("  ");
					handler.AppendFormatted(task.Label);
					handler.AppendLiteral(" [");
					handler.AppendFormatted(task.Kind);
					handler.AppendLiteral("] ");
					handler.AppendFormatted(task.Course);
					stringBuilder4.AppendLine(ref handler);
				}
			}
		}
		catch (Exception ex)
		{
			Exception ex2 = ex;
			report.AppendLine("Erreur : " + ex2.Message);
		}
		try
		{
			File.WriteAllText(path, report.ToString());
		}
		catch (Exception ex3) when ((ex3 is IOException || ex3 is UnauthorizedAccessException) ? true : false)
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
			Exception ex2 = ex;
			text = "Erreur : " + ex2.Message;
		}
		try
		{
			File.WriteAllText(path, $"Question : {question}\n\n{text}\n");
		}
		catch (Exception ex3) when ((ex3 is IOException || ex3 is UnauthorizedAccessException) ? true : false)
		{
		}
		Application.Current.Shutdown();
	}

	private static void RunWakeProbe(string input, string output)
	{
		StringBuilder stringBuilder = new StringBuilder();
		try
		{
			using WaveFileReader waveFileReader = new WaveFileReader(input);
			StringBuilder stringBuilder2 = stringBuilder;
			StringBuilder stringBuilder3 = stringBuilder2;
			StringBuilder.AppendInterpolatedStringHandler handler = new StringBuilder.AppendInterpolatedStringHandler(27, 3, stringBuilder2);
			handler.AppendLiteral("WAV ");
			handler.AppendFormatted(waveFileReader.WaveFormat.SampleRate);
			handler.AppendLiteral(" Hz, ");
			handler.AppendFormatted(waveFileReader.WaveFormat.Channels);
			handler.AppendLiteral(" canal(aux), ");
			handler.AppendFormatted(waveFileReader.WaveFormat.BitsPerSample);
			handler.AppendLiteral(" bits");
			stringBuilder3.AppendLine(ref handler);
			byte[] array = new byte[waveFileReader.Length];
			waveFileReader.Read(array, 0, array.Length);
			short[] array2 = new short[array.Length / 2];
			Buffer.BlockCopy(array, 0, array2, 0, array2.Length * 2);
			using WakeDetector wakeDetector = new WakeDetector(WakeWord.Folder);
			float num = 0f;
			for (int i = 0; i + 1280 <= array2.Length; i += 1280)
			{
				short[] array3 = new short[1280];
				Array.Copy(array2, i, array3, 0, 1280);
				num = Math.Max(num, wakeDetector.Push(array3));
			}
			stringBuilder2 = stringBuilder;
			StringBuilder stringBuilder4 = stringBuilder2;
			handler = new StringBuilder.AppendInterpolatedStringHandler(17, 1, stringBuilder2);
			handler.AppendLiteral("meilleure note : ");
			handler.AppendFormatted(num, "0.000");
			stringBuilder4.AppendLine(ref handler);
		}
		catch (Exception ex)
		{
			stringBuilder.AppendLine("Erreur : " + ex);
		}
		try
		{
			File.WriteAllText(output, stringBuilder.ToString());
		}
		catch (Exception)
		{
		}
		Application.Current.Shutdown();
	}

	private static void Snapshot(string path)
	{
		//IL_00a2: Unknown result type (might be due to invalid IL or missing references)
		//IL_00a7: Unknown result type (might be due to invalid IL or missing references)
		string fileName = System.IO.Path.GetFileName(path);
		if (fileName.StartsWith("bubble", StringComparison.OrdinalIgnoreCase) || fileName.StartsWith("rappel", StringComparison.OrdinalIgnoreCase))
		{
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
			appConfig.Ui.OrbSize = 120.0;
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
				preview.SetProgress(0.62);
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
		bool settings = path.EndsWith("-settings.png", StringComparison.OrdinalIgnoreCase) || path.EndsWith("-settings-settings.png", StringComparison.OrdinalIgnoreCase);
		bool empty = path.EndsWith("-empty.png", StringComparison.OrdinalIgnoreCase);
		bool schedule = path.EndsWith("-schedule.png", StringComparison.OrdinalIgnoreCase);
		bool settingsVoice = path.Contains("settings-voix", StringComparison.OrdinalIgnoreCase);
		bool settingsEnt = path.Contains("settings-monent", StringComparison.OrdinalIgnoreCase);
		bool settingsBottom = path.Contains("settings-ent", StringComparison.OrdinalIgnoreCase);
		bool settingsWake = path.Contains("settings-wake", StringComparison.OrdinalIgnoreCase);
		bool settingsKeys = path.Contains("settings-cles", StringComparison.OrdinalIgnoreCase);
		bool settingsMoodle = path.Contains("settings-moodle", StringComparison.OrdinalIgnoreCase);
		bool homework = path.EndsWith("-homework.png", StringComparison.OrdinalIgnoreCase);
		bool revision = path.EndsWith("-revision.png", StringComparison.OrdinalIgnoreCase);
		bool chatPreview = path.EndsWith("-chat.png", StringComparison.OrdinalIgnoreCase);
		bool markdownPreview = path.EndsWith("-md.png", StringComparison.OrdinalIgnoreCase);
		((DispatcherObject)window).Dispatcher.BeginInvoke((Delegate)(Func<Task>)(async () =>
		{
			if (settingsMoodle)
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
			else if (revision)
			{
				window.PreviewRevision();
			}
			else if (markdownPreview)
			{
				chat.Messages.Add(new ChatMessage("user", "Explique-moi les fractions simplement."));
				chat.Messages.Add(new ChatMessage("assistant", "Une fraction, c'est **un partage en parts égales** : le nombre du bas dit en combien de parts on coupe, celui du haut combien on en prend.\r\n\r\n## Un exemple\r\n\r\nDans 3/4, on coupe une pizza en **4 parts** et on en mange **3**.\r\n\r\n- le bas (4) : le nombre total de parts ;\r\n- le haut (3) : les parts prises.\r\n\r\n| Fraction | Décimal |\r\n|---|---|\r\n| 1/2 | 0,5 |\r\n| 3/4 | 0,75 |\r\n\r\n> Astuce : 2/4 et 1/2 donnent la même quantité."));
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
				Motion.Equalizer(bars, listening: false);
				Motion.Typing(dots, running: false);
				File.WriteAllText(path, "ok" + Environment.NewLine);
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

	private void OpenBoardHint()
	{
		ShowBoard(new BoardScene("Tableau blanc", new _003C_003Ez__ReadOnlyArray<BoardElement>(new BoardElement[5]
		{
			new BoardElement
			{
				Id = "titre",
				Kind = "texte",
				X1 = 80.0,
				Y1 = 60.0,
				Text = "Demande-moi une explication",
				Width = 34.0,
				Color = "encre"
			},
			new BoardElement
			{
				Id = "suite",
				Kind = "texte",
				X1 = 80.0,
				Y1 = 150.0,
				Text = "Je dessine la figure et je parle en même temps.",
				Width = 22.0,
				Color = "gris"
			},
			new BoardElement
			{
				Id = "cercle",
				Kind = "cercle",
				X1 = 740.0,
				Y1 = 330.0,
				Radius = 120.0,
				Color = "bleu",
				Filled = true
			},
			new BoardElement
			{
				Id = "rayon",
				Kind = "fleche",
				X1 = 740.0,
				Y1 = 330.0,
				X2 = 830.0,
				Y2 = 268.0,
				Color = "orange"
			},
			new BoardElement
			{
				Id = "r",
				Kind = "texte",
				X1 = 790.0,
				Y1 = 270.0,
				Text = "r",
				Width = 24.0,
				Color = "orange"
			}
		}), new _003C_003Ez__ReadOnlyArray<BoardStep>(new BoardStep[4]
		{
			new BoardStep("", new[] { "titre" }, Array.Empty<string>(), Array.Empty<string>()),
			new BoardStep("", new[] { "suite" }, Array.Empty<string>(), Array.Empty<string>()),
			new BoardStep("", new[] { "cercle" }, Array.Empty<string>(), new[] { "cercle" }),
			new BoardStep("", new string[2] { "rayon", "r" }, Array.Empty<string>(), new[] { "rayon" })
		})));
	}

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
			StringBuilder stringBuilder = report;
			StringBuilder.AppendInterpolatedStringHandler handler = new StringBuilder.AppendInterpolatedStringHandler(14, 2, stringBuilder);
			handler.AppendLiteral("Cible en (");
			handler.AppendFormatted(center.X, "0");
			handler.AppendLiteral(", ");
			handler.AppendFormatted(center.Y, "0");
			handler.AppendLiteral(").");
			stringBuilder.AppendLine(ref handler);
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

	private string ShowBoard(BoardScene scene)
	{
		if (_board == null)
		{
			_board = new WhiteboardWindow(_voice);
		}
		_board.ShowScene(scene);
		return "Tableau affiché à l'écran : « " + scene.Title + " », " + scene.Elements.Count + " élément(s) en " + scene.Steps.Count + " étape(s).";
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
		string report = "FAIL";
		try
		{
			Board.Show = (BoardScene script) => ShowBoard(script);
			report = ToolBox.BoardForCheck(File.ReadAllText(jsonPath));
			await Task.Delay(700);
			if (_board != null)
			{
				_board.SkipToEnd();
				await Task.Delay(250);
				SavePng((FrameworkElement)_board.Content, pngPath);
				_board.Close();
			}
		}
		catch (Exception ex)
		{
			Exception error = ex;
			report = "FAIL " + error.Message;
		}
		finally
		{
			File.WriteAllText(pngPath + ".txt", report);
			Shutdown();
		}
	}

	/// <summary>
	/// Vérification de développement : joue une vraie demande dans le vrai
	/// ChatService (prompt système, relance, outils), capture la scène du tableau
	/// et l'enregistre pour inspection.
	/// </summary>
	private async void RunShareInstanceAsync(string role, string path)
	{
		var report = new StringBuilder();
		WhiteboardWindow? window = null;
		BoardShare? share = null;
		try
		{
			window = new WhiteboardWindow
			{
				WindowState = WindowState.Normal,
				WindowStartupLocation = WindowStartupLocation.Manual,
				Left = role == "host" ? 60 : 950,
				Top = 60,
				Width = 800,
				Height = 650,
				Topmost = true,
			};
			window.ShowScene(BoardTemplates.Frise("Partage " + role));
			window.SkipToEnd();
			share = new BoardShare();
			window.AttachShare(share);
			if (role == "host")
			{
				var joined = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
				share.ClientJoined += () => joined.TrySetResult();
				share.Host(47996, localOnly: true);
				share.SendScene(window.Scene);
				File.WriteAllText(path + ".ready", "ready");
				await Task.WhenAny(joined.Task, Task.Delay(15000));
				await Task.Delay(500);
				window.AddTestStroke();
				await Task.Delay(1500);
			}
			else
			{
				await share.JoinAsync("127.0.0.1", 47996);
				await Task.Delay(5000);
			}
			report.AppendLine("rôle : " + role);
			report.AppendLine("scène : " + window.Scene.Title);
			report.AppendLine("traits : " + window.InkStrokeCount);
		}
		catch (Exception ex)
		{
			report.AppendLine("échec : " + ex);
		}
		finally
		{
			share?.Dispose();
			window?.Close();
		}
		File.WriteAllText(path, report.ToString());
		Shutdown();
	}

	private async void RunUiCheckAsync(string path)
	{
		string folder = System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(path)) ?? Directory.GetCurrentDirectory();
		File.WriteAllText(path, await SelfTest.RunAsync(folder));
		Shutdown();
	}

	private async void RunTemplateCheckAsync(string name, string path)
	{
		try
		{
			BoardScene scene = name.ToLowerInvariant() switch
			{
				"frise" => BoardTemplates.Frise("Frise chronologique"),
				"carte" => BoardTemplates.CarteMentale("Carte mentale"),
				_ => BoardTemplates.Organigramme("Organigramme"),
			};
			var window = new WhiteboardWindow();
			window.ShowScene(scene);
			window.SkipToEnd();
			await Task.Delay(500);
			SavePng((FrameworkElement)window.Content, path);
			window.Close();
		}
		catch (Exception ex)
		{
			File.WriteAllText(path + ".txt", ex.ToString());
		}
		Shutdown();
	}

	private async void RunExportCheckAsync(string path)
	{
		try
		{
			var window = new WhiteboardWindow();
			window.ShowScene(BoardTemplates.Frise("Frise chronologique"));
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
		Shutdown();
	}

	private async void RunShareCheckAsync(string path)
	{
		StringBuilder report = new StringBuilder();
		BoardShare? host = null;
		BoardShare? client = null;
		try
		{
			bool scene = false;
			int inkPoints = 0;
			bool moved = false;
			host = new BoardShare();
			host.InkReceived += (points, _, _) => inkPoints = points.Count;
			host.MoveReceived += (_, _, _) => moved = true;
			host.Host(47991, localOnly: true);

			client = new BoardShare();
			client.SceneReceived += _ => scene = true;
			await client.JoinAsync("127.0.0.1", 47991);

			var test = new BoardScene("Partage",
				[new BoardElement { Id = "a", Kind = "point", X1 = 10, Y1 = 10 }],
				[new BoardStep("test", ["a"], [], [])]);
			host.SendScene(test);
			await Task.Delay(400);
			client.SendInk([new BoardPoint(1, 2), new BoardPoint(3, 4)], "#FF112233", 3);
			client.SendMove("a", 10, 20);
			await Task.Delay(500);
			report.AppendLine("scène reçue : " + (scene ? "oui" : "non"));
			report.AppendLine("trait reçu : " + inkPoints + " point(s)");
			report.AppendLine("déplacement reçu : " + (moved ? "oui" : "non"));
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
		StringBuilder report = new StringBuilder();
		BoardScene? scene = null;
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
			Board.Show = (BoardScene captured) =>
			{
				scene = captured;
				return "ok";
			};
			ChatService chat = new ChatService(config, secrets, voice, school, brain, tools, skills);
			await chat.SendAsync(question, speak: false);
			report.AppendLine("question : " + question);
			ChatMessage? answer = chat.Messages.LastOrDefault(message => message.Role == "assistant");
			report.AppendLine("réponse : " + (answer is null ? "aucune" : answer.Text));
			if (scene is null)
			{
				report.AppendLine("tableau : aucun");
			}
			else
			{
				report.AppendLine("tableau : " + scene.Title + " · " + scene.Elements.Count + " élément(s)");
				report.AppendLine("types : " + string.Join(", ", scene.Elements.Select(element => element.Id + "=" + element.Kind)));
				report.AppendLine("carrés : " + scene.Elements.Count(element => element.Kind == "carre"));
				report.AppendLine("libellés : " + string.Join(", ", scene.Elements
					.Where(element => element.Kind == "carre" && element.Label.Length > 0)
					.Select(element => element.Id + "=" + element.Label)));
				// Le carré de l'hypoténuse doit avoir un côté exactement confondu
				// avec BC : c'est le défaut qui a motivé tout ce contrôle.
				BoardElement? hypotenuse = scene.Elements.FirstOrDefault(element =>
						element.Kind == "segment" && element.Id.Equals("bc", StringComparison.OrdinalIgnoreCase));
				if (hypotenuse is not null)
				{
					bool glued = scene.Elements
						.Where(element => element.Kind == "carre" && element.Points.Count >= 4)
						.Any(square =>
							(Near(square.Points[0], square.Points[1], hypotenuse) ||
							 Near(square.Points[1], square.Points[0], hypotenuse)));
					report.AppendLine("carré collé à BC : " + (glued ? "OUI" : "NON"));
				}
				ShowBoard(scene);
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

	private async void RunBoardCheckAsync(string path)
	{
		try
		{
			WhiteboardWindow board = new WhiteboardWindow
			{
				Width = 880.0,
				Height = 590.0,
				Left = 40.0,
				Top = 40.0
			};
			board.ShowScene(ThalesScene());
			await Task.Delay(400);
			board.SkipToEnd();
			await Task.Delay(300);
			SavePng((FrameworkElement)board.Content, path);
			board.Close();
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

	private static BoardScene ThalesScene()
	{
		return new BoardScene("Thalès, en clair", new _003C_003Ez__ReadOnlyArray<BoardElement>(new BoardElement[16]
		{
			new BoardElement
			{
				Id = "titre",
				Kind = "texte",
				X1 = 60.0,
				Y1 = 26.0,
				Text = "Thalès, en clair",
				Width = 30.0,
				Color = "encre"
			},
			new BoardElement
			{
				Id = "a",
				Kind = "point",
				X1 = 200.0,
				Y1 = 500.0,
				Color = "bleu"
			},
			new BoardElement
			{
				Id = "b",
				Kind = "point",
				X1 = 820.0,
				Y1 = 500.0,
				Color = "bleu"
			},
			new BoardElement
			{
				Id = "c",
				Kind = "point",
				X1 = 520.0,
				Y1 = 150.0,
				Color = "bleu"
			},
			new BoardElement
			{
				Id = "ab",
				Kind = "segment",
				X1 = 200.0,
				Y1 = 500.0,
				X2 = 820.0,
				Y2 = 500.0,
				Color = "encre"
			},
			new BoardElement
			{
				Id = "ac",
				Kind = "segment",
				X1 = 200.0,
				Y1 = 500.0,
				X2 = 520.0,
				Y2 = 150.0,
				Color = "encre"
			},
			new BoardElement
			{
				Id = "bc",
				Kind = "segment",
				X1 = 820.0,
				Y1 = 500.0,
				X2 = 520.0,
				Y2 = 150.0,
				Color = "encre"
			},
			new BoardElement
			{
				Id = "m",
				Kind = "point",
				X1 = 480.0,
				Y1 = 500.0,
				Color = "orange"
			},
			new BoardElement
			{
				Id = "n",
				Kind = "point",
				X1 = 376.0,
				Y1 = 308.0,
				Color = "orange"
			},
			new BoardElement
			{
				Id = "mn",
				Kind = "segment",
				X1 = 480.0,
				Y1 = 500.0,
				X2 = 376.0,
				Y2 = 308.0,
				Color = "orange",
				Dashed = true
			},
			new BoardElement
			{
				Id = "la",
				Kind = "texte",
				X1 = 172.0,
				Y1 = 514.0,
				Text = "A",
				Width = 22.0,
				Color = "gris"
			},
			new BoardElement
			{
				Id = "lb",
				Kind = "texte",
				X1 = 832.0,
				Y1 = 514.0,
				Text = "B",
				Width = 22.0,
				Color = "gris"
			},
			new BoardElement
			{
				Id = "lc",
				Kind = "texte",
				X1 = 500.0,
				Y1 = 108.0,
				Text = "C",
				Width = 22.0,
				Color = "gris"
			},
			new BoardElement
			{
				Id = "lm",
				Kind = "texte",
				X1 = 458.0,
				Y1 = 512.0,
				Text = "M",
				Width = 20.0,
				Color = "orange"
			},
			new BoardElement
			{
				Id = "ln",
				Kind = "texte",
				X1 = 344.0,
				Y1 = 286.0,
				Text = "N",
				Width = 20.0,
				Color = "orange"
			},
			new BoardElement
			{
				Id = "concl",
				Kind = "texte",
				X1 = 60.0,
				Y1 = 118.0,
				Text = "AM/AB = AN/AC",
				Width = 24.0,
				Color = "violet"
			}
		}), new _003C_003Ez__ReadOnlyArray<BoardStep>(new BoardStep[6]
		{
			new BoardStep("Je pose les trois points du triangle.", new _003C_003Ez__ReadOnlyArray<string>(new string[3] { "a", "b", "c" }), Array.Empty<string>(), new _003C_003Ez__ReadOnlySingleElementList<string>("a")),
			new BoardStep("Je trace les côtés AB, AC et BC.", new _003C_003Ez__ReadOnlyArray<string>(new string[3] { "ab", "ac", "bc" }), Array.Empty<string>(), new _003C_003Ez__ReadOnlySingleElementList<string>("bc")),
			new BoardStep("Je place M sur AB et N sur AC.", new _003C_003Ez__ReadOnlyArray<string>(new string[2] { "m", "n" }), Array.Empty<string>(), new _003C_003Ez__ReadOnlySingleElementList<string>("m")),
			new BoardStep("Je relie M et N : la droite est parallèle à BC.", new _003C_003Ez__ReadOnlySingleElementList<string>("mn"), Array.Empty<string>(), new _003C_003Ez__ReadOnlySingleElementList<string>("mn")),
			new BoardStep("Je nomme les points.", new _003C_003Ez__ReadOnlyArray<string>(new string[5] { "la", "lb", "lc", "lm", "ln" }), Array.Empty<string>(), new _003C_003Ez__ReadOnlySingleElementList<string>("lc")),
			new BoardStep("Alors les rapports sont égaux.", new _003C_003Ez__ReadOnlySingleElementList<string>("concl"), Array.Empty<string>(), new _003C_003Ez__ReadOnlySingleElementList<string>("concl"))
		}));
	}

	private static bool Near(BoardPoint a, BoardPoint b, BoardElement segment) =>
		Same(a, segment.X1, segment.Y1) && Same(b, segment.X2, segment.Y2) ||
		Same(a, segment.X2, segment.Y2) && Same(b, segment.X1, segment.Y1);

	private static bool Same(BoardPoint point, double x, double y) =>
		Math.Abs(point.X - x) < 0.01 && Math.Abs(point.Y - y) < 0.01;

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
		num2 = 2;
		List<EntLesson> list5 = new List<EntLesson>(num2);
		CollectionsMarshal.SetCount(list5, num2);
		Span<EntLesson> span5 = CollectionsMarshal.AsSpan(list5);
		span5[0] = Lesson(dateOnly4, "08:00", "09:00", "Mathématiques", "Exercices : Thalès", "A 101", "M. Benali");
		span5[1] = Lesson(dateOnly4, "09:05", "10:00", "Histoire-Géographie", "", "B 204", "M. Morenas");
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

	[DllImport("user32.dll", SetLastError = true)]
	private static extern bool RegisterHotKey(nint hWnd, int id, uint modifiers, uint vk);

	[DllImport("user32.dll", SetLastError = true)]
	private static extern bool UnregisterHotKey(nint hWnd, int id);
}

// Types de collection internes au compilateur, reconstruits tels quels par la
// décompilation : ils gardent les listes littérales du code d'origine.
internal sealed class _003C_003Ez__ReadOnlyArray<T>(T[] items) : List<T>(items);

internal sealed class _003C_003Ez__ReadOnlySingleElementList<T>(T item) : List<T> { }
