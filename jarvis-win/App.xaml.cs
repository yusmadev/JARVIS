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

	private BoardWindow? _board;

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

	private EventWaitHandle? _activate;

	private RegisteredWaitHandle? _activateWait;

	private bool _closeNoticeShown;

	private bool _transcribing;

	private bool _snapshotMode;

	private const string MarkdownSample = "Une fraction, c'est **un partage en parts égales** : le nombre du bas dit en combien de parts on coupe, celui du haut combien on en prend.\r\n\r\n## Un exemple\r\n\r\nDans 3/4, on coupe une pizza en **4 parts** et on en mange **3**.\r\n\r\n- le bas (4) : le nombre total de parts ;\r\n- le haut (3) : les parts prises.\r\n\r\n| Fraction | Décimal |\r\n|---|---|\r\n| 1/2 | 0,5 |\r\n| 3/4 | 0,75 |\r\n\r\n> Astuce : 2/4 et 1/2 donnent la même quantité.";

	/// <summary>
	/// Thème, échelle du texte et animations : posés avant la première fenêtre,
	/// parce que les styles ont lié leurs pinceaux au chargement des XAML. Les
	/// rendus de contrôle passent par ici aussi, sinon ils montreraient la
	/// palette par défaut au lieu de celle de l'élève.
	/// </summary>
	internal static void ApplyLook(AppConfig config)
	{
		Jarvis.Ui.ThemePalette.Apply(config);
		Jarvis.Ui.Markdown.Scale = Math.Clamp(config.Ui.TextScale, 0.85, 1.3);
		Jarvis.Ui.Motion.ForceReduce = config.Ui.ReduceMotion;
	}

	public event Action? HotkeyChanged;

	protected override void OnStartup(StartupEventArgs e)
	{
		base.OnStartup(e);
		// Curseurs et cases réagissent partout de la même façon.
		Jarvis.Ui.Motion.Install();
		// Les menus contextuels s'ouvrent en 0,15 s, sauf animations réduites
		// (Motion.Fade coupe tout quand le réglage l'exige).
		EventManager.RegisterClassHandler(typeof(ContextMenu), ContextMenu.OpenedEvent,
			new RoutedEventHandler((sender, _) =>
			{
				if (sender is ContextMenu menu)
				{
					Jarvis.Ui.Motion.Fade(menu, 0.15);
				}
			}));
#if !JARVIS_RELEASE
		// Les commandes de vérification (--snapshot, --ent-check…) ne sont
		// compilées qu'en Debug : l'exe livré ne les embarque pas
		// (voir Jarvis.csproj).
		if (TryRunDevCommand(e.Args))
		{
			return;
		}
#endif
		bool testProfile = e.Args.Contains("--test-profile");
		if (testProfile)
		{
			string? dataDir = Environment.GetEnvironmentVariable("JARVIS_DATA_DIR");
			if (string.IsNullOrWhiteSpace(dataDir))
			{
				MessageBox.Show("Le mode de test exige un dossier temporaire via JARVIS_DATA_DIR.", "Jarvis — test isolé", MessageBoxButton.OK, MessageBoxImage.Hand);
				Shutdown();
				return;
			}
		}
		_mutex = new Mutex(initiallyOwned: true, testProfile ? ("Jarvis.Desktop.SingleInstance.Test." + Environment.ProcessId) : "Jarvis.Desktop.SingleInstance", out var createdNew);
		string activateName = testProfile
			? "Jarvis.Desktop.Activate.Test." + Environment.ProcessId
			: "Jarvis.Desktop.Activate";
		if (!createdNew)
		{
			// Une deuxième icône ne doit pas « ne rien faire » : elle ramène au
			// premier plan la fenêtre de l'instance déjà lancée.
			SignalRunningInstance(activateName);
			Shutdown();
			return;
		}
		_activate = new EventWaitHandle(false, EventResetMode.AutoReset, activateName, out _);
		_activateWait = ThreadPool.RegisterWaitForSingleObject(_activate, (_, _) =>
			Dispatcher.BeginInvoke(new Action(ShowRunningWindow)), null, Timeout.Infinite, false);
		// Une panne doit laisser une trace lisible : le journal, puis la bulle.
		Log.Install();
		DispatcherUnhandledException += (_, args) =>
		{
			args.Handled = true;
			Log.Error("interface", args.Exception);
			MessageBox.Show(args.Exception.Message, "Jarvis", MessageBoxButton.OK, MessageBoxImage.Exclamation);
		};
		_config = AppConfig.Load();
		ApplyLook(_config);
		// « Ouvre Moodle » suit le réglage de l'élève, plus une adresse de lycée.
		ComputerTools.MoodleUrl = () => _config.Moodle.Url;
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
		ComputerTools.Confirm = (title, detail) => Dispatcher.Invoke(() =>
		{
			// Une demande d'accord suspend la réponse : sans signal visible,
			// la boule continuait de « réfléchir » alors qu'elle attendait l'élève.
			_orb?.SetState(OrbState.Thinking);
			ShowBubble("J'ai besoin de ton accord : " + title);
			try
			{
				return MessageBox.Show(detail, "Jarvis — " + title, MessageBoxButton.YesNo,
					MessageBoxImage.Question) == MessageBoxResult.Yes;
			}
			finally
			{
				RestOrb();
			}
		});
		_chat = new ChatService(_config, _secrets, _voice, _school, _brain, new ToolBox(_ent, _moodle, _brain, _config, _skills, _mcp, _secrets), _skills);
		_ = SyncBrainAsync();
		DispatcherTimer brainTimer = new DispatcherTimer
		{
			Interval = TimeSpan.FromMinutes(30)
		};
		brainTimer.Tick += async (_, _) => await SyncBrainAsync();
		brainTimer.Start();
		_wake = new WakeWord(_config);
		_wake.Detected += () =>
		{
			Dispatcher.InvokeAsync(OnWakeDetected);
		};
		BargeIn.Sensitivity = _config.Voice.BargeSensitivity;
		_bargeIn = new BargeIn();
		_bargeIn.Spoken += () =>
		{
			Dispatcher.InvokeAsync(OnBargeIn);
		};
		_voice.SpeakingChanged += speaking => Dispatcher.InvokeAsync(() => OnVoiceSpeaking(speaking));
		_voice.ErrorChanged += () => Dispatcher.InvokeAsync(() =>
		{
			if (_voice.LastError.Length != 0 && _voice.LastError != _lastVoiceError)
			{
				_lastVoiceError = _voice.LastError;
				ShowBubble(_voice.LastError);
			}
		});
		if (_auraLive != null)
		{
			_config.SetupCompleted = true;
		}
		bool setupOpen = false;
		void ShowSetup()
		{
			if (setupOpen)
			{
				return;
			}
			setupOpen = true;
			try
			{
				new SetupWindow(_config, _secrets, _ent, OpenEntLogin, () => { }).ShowDialog();
			}
			finally
			{
				setupOpen = false;
			}
		}

		if (!_config.SetupCompleted)
		{
			ShowSetup();
		}
		_chat.BusyChanged += busy => Dispatcher.Invoke(() =>
		{
			// Pendant l'enregistrement, c'est le micro qui pilote la boule.
			if (_mic?.IsRecording == true)
			{
				return;
			}
			if (busy)
			{
				_orb.SetState(OrbState.Thinking);
			}
			else if (!_voice.IsSpeaking)
			{
				_orb.SetState(OrbState.Idle);
			}
		});
		_chat.SpeakingChanged += speaking => Dispatcher.Invoke(() =>
			_orb.SetState(speaking ? OrbState.Talking : _chat.IsBusy ? OrbState.Thinking : OrbState.Idle));
		// Une panne de clé se voit sur le personnage : la bulle de texte passe,
		// la boule reste, et c'est elle qu'on regarde toute la journée.
		_chat.KeyMissing += () => Dispatcher.InvokeAsync(() =>
		{
			FlashAlert();
			// Une question posée sans clé : la fenêtre de départ revient avec son
			// bouton unique, plutôt qu'un message qui renvoie vers sept champs.
			ShowSetup();
		});
		_main = new MainWindow(_config, _secrets, _voice, _chat, new RevisionStore(), _ent, ToggleMic, ApplyAppearance, OpenEntLogin, UpdateHotkey, _wake, SetWakeEnabled, _mcp, ListenForQuizAsync);
		HotkeyChanged += _main.RefreshHotkeyDisplay;
		// Se replier sur la boule ne doit pas ressembler à un plantage ou à une sortie.
		_main.HiddenToOrb += () => Dispatcher.BeginInvoke(new Action(ShowCloseNotice), DispatcherPriority.Background);
		_orb = new OrbWindow(_config, OpenMain, OpenSettings, ToggleMic, Quit, SetFocus, OpenBoardHint);
		_orb.ShowInTaskbar = testProfile;
		_orb.SourceInitialized += (object? _, EventArgs _) =>
		{
			RegisterHotkey();
		};
		_orb.Show();
		DesktopSignals.Began += activity => Dispatcher.InvokeAsync(() =>
		{
			if (!_snapshotMode && _config.Ui.Aura)
			{
				(_aura ??= new DesktopOverlay()).Flash(activity);
			}
		});
		DesktopSignals.Clicked += (x, y) => Dispatcher.InvokeAsync(() =>
		{
			if (!_snapshotMode && _config.Ui.Aura)
			{
				(_aura ??= new DesktopOverlay()).Pulse(x, y);
			}
		});
		Board.Show = document => Dispatcher.Invoke(() => ShowBoard(document));
#if !JARVIS_RELEASE
		if (_auraLive != null)
		{
			Dispatcher.InvokeAsync(() => _ = RunAuraLiveAsync(_auraLive));
		}
#endif
		_chat.Messages.CollectionChanged += OnMessageAdded;
		DispatcherTimer reminderTimer = new DispatcherTimer
		{
			Interval = TimeSpan.FromMinutes(30)
		};
		reminderTimer.Tick += (_, _) => CheckReminders();
		reminderTimer.Start();
		// Une première fois, dès que l'interface est au repos.
		Dispatcher.InvokeAsync(CheckReminders, DispatcherPriority.Background);
		if (_config.Wake.Enabled)
		{
			StartWake();
		}
		_main.IsVisibleChanged += (_, _) =>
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
		WakeWord? wake = _wake;
		return wake is null ? Task.FromResult(true) : Task.Run(() => wake.Stop());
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

	/// <summary>La boule passe au rouge quelques secondes, puis revient au repos.</summary>
	private async void FlashAlert()
	{
		if (_orb is null)
		{
			return;
		}
		_orb.SetState(OrbState.Alert);
		try
		{
			await Task.Delay(TimeSpan.FromSeconds(8));
		}
		catch (TaskCanceledException)
		{
			return;
		}
		RestOrb();
	}

	private void RestOrb()
	{
		if (_orb is null)
		{
			return;
		}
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
			Task.Delay(1200).ContinueWith(_ => Dispatcher.InvokeAsync(ResumeWake));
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
				_chat.PostSystem(ex.Message);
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
		if (e.Action != NotifyCollectionChangedAction.Add || e.NewItems is not { } added || _main.IsVisible)
		{
			return;
		}
		foreach (ChatMessage message in added)
		{
			if (message.Role == "assistant" && message.Text.Length > 0)
			{
				ShowBubble(message.Text);
			}
		}
	}

	private void ShowBubble(string text)
	{
		// La boule peut encore manquer si une erreur survient au tout début du démarrage.
		if (_orb is not { IsVisible: true })
		{
			return;
		}
		_bubble ??= CreateBubble();
		_bubble.ShowText(text, _orb.ScreenBounds, _orb.MonitorArea);
	}

	private BubbleWindow CreateBubble()
	{
		BubbleWindow bubble = new BubbleWindow();
		bubble.OpenRequested += OpenMain;
		return bubble;
	}

	private void SetFocus(bool on)
	{
		_focusTimer?.Stop();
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
		_focusTimer.Tick += (_, _) =>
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
		if (!_ent.Connected || _lastReminder == DateTime.Today)
		{
			return;
		}
		try
		{
			IReadOnlyList<EntHomework> items = await _ent.HomeworkAsync(7);
			List<(EntHomework Item, DateTimeOffset Due)> urgent = [];
			foreach (EntHomework item in items)
			{
				// Un devoir non fait, dont l'échéance tombe demain au plus tard.
				if (!item.Done && item.Due is { } due && due.ToLocalTime().Date <= DateTime.Today.AddDays(1))
				{
					urgent.Add((item, due));
				}
			}
			if (urgent.Count == 0)
			{
				return;
			}
			_lastReminder = DateTime.Today;
			string body = string.Join(Environment.NewLine, urgent.Take(3).Select(entry =>
			{
				string when = entry.Due.ToLocalTime().Date == DateTime.Today ? "aujourd'hui" : "demain";
				return $"• {entry.Item.Subject} — {entry.Item.Title} ({when})";
			}));
			ReminderWindow toast = new ReminderWindow();
			toast.OpenRequested += OpenMain;
			toast.ShowReminder(urgent.Count == 1 ? "Un devoir à rendre" : "Des devoirs à rendre", body);
		}
		catch (Exception ex)
		{
			Log.Error("rappel des devoirs", ex);
		}
	}

	private void OpenSettings()
	{
		_main.ShowSettings();
	}

		private void OpenEntLogin()
	{
		MainWindow? main = _main;
		var flow = new EntLoginFlow(_ent.Auth);
		LoginWindow login = new(flow)
		{
			// La fenêtre de connexion se ferme avec la fenêtre principale quand
			// elle est déjà ouverte (au tout premier démarrage, il n'y en a pas).
			Owner = main is { IsVisible: true } ? main : null,
		};
		if (login.ShowDialog() == true && flow.Profile is { } profile)
		{
			_ent.AcceptLogin(profile);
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
		uint previousModifiers = _config.Hotkey.Modifiers;
		uint previousKey = _config.Hotkey.Key;
		if (modifiers == previousModifiers && key == previousKey)
		{
			return true;
		}
		if (_hotkeySource == null)
		{
			return false;
		}
		nint handle = _hotkeySource.Handle;
		if (!RegisterHotKey(handle, TemporaryHotkeyId, modifiers, key))
		{
			_chat.PostSystem("Ce raccourci est déjà utilisé par Windows ou une autre application. Choisis-en un autre dans les réglages.");
			return false;
		}
		// La nouvelle combinaison est testée sur l'identifiant permanent avant
		// de lâcher l'ancienne : si elle ne prend pas, l'ancienne reste active.
		bool freed = UnregisterHotKey(handle, HotkeyId);
		bool taken = freed && RegisterHotKey(handle, HotkeyId, modifiers, key);
		UnregisterHotKey(handle, TemporaryHotkeyId);
		if (!taken)
		{
			if (freed)
			{
				TryRegisterConfiguredHotkey();
			}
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
		if (msg == WmHotkey && (int)wParam == HotkeyId)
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
			catch (Exception ex)
			{
				_chat.PostSystem(ex.Message);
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
				UnregisterHotKey(_hotkeySource.Handle, HotkeyId);
				UnregisterHotKey(_hotkeySource.Handle, TemporaryHotkeyId);
				_hotkeySource.RemoveHook(HotkeyHook);
			}
			_wake?.Stop();
			_bargeIn?.Stop();
			_mic?.Dispose();
			_mcp?.Dispose();
			_voice.Dispose();
			_focusTimer?.Stop();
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
			// Un démarrage interrompu (tests, mode instantané) laisse le champ vide.
			_voice?.Dispose();
		}
		_activateWait?.Unregister(null);
		_activate?.Dispose();
		_mutex?.Dispose();
		base.OnExit(e);
	}


	/// <summary>
	/// La réponse à voix haute du quiz : micro, silence, transcription Whisper.
	/// Sans clé Groq, renvoie null : l'élève écrit sa réponse, le quiz continue.
	/// </summary>
	private async Task<string?> ListenForQuizAsync(CancellationToken token)
	{
		string key = _secrets.Get("groq");
		if (string.IsNullOrWhiteSpace(key))
		{
			return null;
		}
		try
		{
			_mic ??= new Microphone();
			_mic.Start();
			if (!_mic.IsRecording)
			{
				return null;
			}
			await _mic.RecordUntilSilenceAsync(TimeSpan.FromSeconds(15), TimeSpan.FromSeconds(1.4), token);
			return (await _mic.StopAndTranscribeAsync(key.Trim(), token)).Trim();
		}
		catch (Exception ex) when (ex is InvalidOperationException or IOException or HttpRequestException
		                               or TaskCanceledException)
		{
			return null;
		}
	}

	private async Task SyncBrainAsync()
	{
		try
		{
			await _brain.SyncAsync();
		}
		catch (Exception ex)
		{
		    Log.Error("synchronisation du cerveau", ex);
		}
	}


	private void OpenBoardHint()
	{
		ShowBoard(new BoardDocument
		{
			Title = "Tableau blanc",
			Shapes =
			[
				new BoardText
				{
					Id = "titre",
					At = new BoardPoint(80, 70),
					Text = "Demande-moi une explication",
					Size = 32,
				},
				new BoardText
				{
					Id = "suite",
					At = new BoardPoint(80, 160),
					Text = "Je dessine la figure et je parle en même temps.",
					Size = 22,
					Style = new BoardStyle("gris"),
				},
				new BoardCircle
				{
					Id = "cercle",
					Center = new BoardPoint(740, 330),
					Radius = 120,
					Style = new BoardStyle("bleu", 2.6, false, true),
				},
				new BoardLine
				{
					Id = "rayon",
					From = new BoardPoint(740, 330),
					To = new BoardPoint(830, 268),
					Arrow = true,
					Style = new BoardStyle("orange"),
				},
				new BoardText
				{
					Id = "r",
					At = new BoardPoint(790, 262),
					Text = "r",
					Size = 24,
					Style = new BoardStyle("orange"),
				},
			],
			Steps =
			[
				new("", ["titre"], [], []),
				new("", ["suite"], [], []),
				new("", ["cercle"], [], ["cercle"]),
				new("", ["rayon", "r"], [], ["rayon"]),
			],
		});
	}

	private string ShowBoard(BoardDocument document)
	{
		if (_board == null)
		{
			_board = new BoardWindow(_voice);
		}
		_board.ShowDocument(document);
		return "Tableau affiché à l'écran : « " + document.Title + " », " + document.Shapes.Count + " forme(s) en " + document.Steps.Count + " étape(s).";
	}


	/// <summary>Réveille l'instance déjà lancée, depuis une seconde icône.</summary>
	private static void SignalRunningInstance(string name)
	{
		for (int attempt = 0; attempt < 8; attempt++)
		{
			try
			{
				using EventWaitHandle handle = EventWaitHandle.OpenExisting(name);
				handle.Set();
				return;
			}
			catch (WaitHandleCannotBeOpenedException)
			{
				// L'autre instance finit juste de démarrer : on lui laisse un instant.
				Thread.Sleep(120);
			}
			catch (UnauthorizedAccessException)
			{
				return;
			}
		}
	}

	/// <summary>Une seconde icône a été cliquée : la fenêtre revient au premier plan.</summary>
	private void ShowRunningWindow()
	{
		if (_main is null)
		{
			return;
		}
		_main.ShowChat();
		_main.Activate();
	}

	/// <summary>Explique une fois que se replier ne veut pas dire quitter.</summary>
	private void ShowCloseNotice()
	{
		if (_closeNoticeShown)
		{
			return;
		}
		_closeNoticeShown = true;
		ShowBubble("Jarvis reste dans la boule. Clic droit dessus, puis « Quitter » pour l'arrêter.");
	}

	[DllImport("user32.dll", SetLastError = true)]
	private static extern bool RegisterHotKey(nint hWnd, int id, uint modifiers, uint vk);

	[DllImport("user32.dll", SetLastError = true)]
	private static extern bool UnregisterHotKey(nint hWnd, int id);
}

