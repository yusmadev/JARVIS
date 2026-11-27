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
	private const int HotkeyId = 1;

	private const int TemporaryHotkeyId = 2;

	private const int WmHotkey = 786;

	private const uint ModAlt = 1u;

	private const uint ModControl = 2u;

	private const uint ModShift = 4u;

	private const uint ModWindows = 8u;

	private AppConfig _config = null!;

	private SecretStore _secrets = null!;

	private Voice _voice = null!;

	private ChatService _chat = null!;

	private EntService _ent = null!;

	private MoodleClient _moodle = null!;

	private SchoolContext _school = null!;

	private Brain _brain = null!;

	private Skills _skills = null!;

	private McpHost _mcp = null!;

	private WakeWord? _wake;

	private BargeIn? _bargeIn;

	private OrbWindow _orb = null!;

	private DesktopOverlay? _aura;

	private WhiteboardWindow? _board;

	private string? _auraLive;

	private MainWindow _main = null!;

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
			string? environmentVariable = Environment.GetEnvironmentVariable("JARVIS_DATA_DIR");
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
		// Une panne doit laisser une trace lisible : le journal, puis la bulle.
		Log.Install();
		DispatcherUnhandledException += (_, args) =>
		{
			args.Handled = true;
			Log.Error("interface", args.Exception);
			MessageBox.Show(args.Exception.Message, "Jarvis", MessageBoxButton.OK, MessageBoxImage.Exclamation);
		};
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
		_ = _mcp.StartAsync();
		ComputerTools.Confirm = (string title, string detail) => ((DispatcherObject)this).Dispatcher.Invoke<bool>((Func<bool>)(() => MessageBox.Show(detail, "Jarvis — " + title, MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes));
		_chat = new ChatService(_config, _secrets, _voice, _school, _brain, new ToolBox(_ent, _moodle, _brain, _config, _skills, _mcp), _skills);
		_ = SyncBrainAsync();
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
				_ = RunAuraLiveAsync(_auraLive);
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
			foreach (EntHomework item in items)
			{
				// Un devoir non fait, dont l'échéance tombe demain au plus tard.
				if (!item.Done && item.Due is { } due &&
					due.ToLocalTime().Date <= DateTime.Today.AddDays(1))
				{
					urgent.Add((item, due));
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
		catch (Exception ex)
		{
		    Log.Error("erreur ignorée", ex);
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


	/// <summary>
	/// Vérification de développement : valide le droit d'écriture sur le cahier
	/// de textes sans changer l'état visible. On renvoie done=false sur un devoir
	/// déjà non fait : l'ENT reçoit un vrai PATCH, mais rien ne bouge pour l'élève.
	/// </summary>
	/// <summary>
	/// Vérification de développement : montre quel devoir serait choisi pour
	/// une phrase, sans rien cocher ni écrire dans l'ENT.
	/// </summary>

	private async Task SyncBrainAsync()
	{
		try
		{
			await _brain.SyncAsync();
		}
		catch (Exception ex)
		{
		    Log.Error("erreur ignorée", ex);
		}
	}


	private void OpenBoardHint()
	{
		ShowBoard(new BoardScene("Tableau blanc", new BoardElement[5]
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
		}, new BoardStep[4]
		{
			new BoardStep("", new[] { "titre" }, Array.Empty<string>(), Array.Empty<string>()),
			new BoardStep("", new[] { "suite" }, Array.Empty<string>(), Array.Empty<string>()),
			new BoardStep("", new[] { "cercle" }, Array.Empty<string>(), new[] { "cercle" }),
			new BoardStep("", new string[2] { "rayon", "r" }, Array.Empty<string>(), new[] { "rayon" })
		}));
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


	/// <summary>
	/// Vérification de développement : joue une vraie demande dans le vrai
	/// ChatService (prompt système, relance, outils), capture la scène du tableau
	/// et l'enregistre pour inspection.
	/// </summary>

	[DllImport("user32.dll", SetLastError = true)]
	private static extern bool RegisterHotKey(nint hWnd, int id, uint modifiers, uint vk);

	[DllImport("user32.dll", SetLastError = true)]
	private static extern bool UnregisterHotKey(nint hWnd, int id);
}

