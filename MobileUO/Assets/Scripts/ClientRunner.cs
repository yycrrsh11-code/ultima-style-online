using ClassicUO;
using ClassicUO.Configuration;
using ClassicUO.Game;
using ClassicUO.Game.GameObjects;
using ClassicUO.Game.Managers;
using ClassicUO.Game.Scenes;
using ClassicUO.Game.UI.Controls;
using ClassicUO.Game.UI.Gumps;
using ClassicUO.Game.UI.Gumps.Login;
using ClassicUO.Network;
using ClassicUO.Utility.Logging;
using Microsoft.Xna.Framework;
using Newtonsoft.Json;
using PreferenceEnums;
using SDL2;
using System;
using System.Globalization;
using System.IO;
using System.Linq;
using UnityEngine;
using GameObject = UnityEngine.GameObject;
using Texture2D = Microsoft.Xna.Framework.Graphics.Texture2D;

public class ClientRunner : MonoBehaviour
{
	private const string DungeonTravelCommand = "[DungeonTravel";
	[SerializeField]
	public bool useGraphicsDrawTexture;
	[SerializeField]
	private bool forceEnterWorld;
	[SerializeField]
	private bool scaleGameToFitScreen;
	[SerializeField]
	private MobileJoystick movementJoystick;
	[SerializeField]
	private bool showMovementJoystickOnNonMobilePlatforms;
	[SerializeField]
	private float[] joystickDeadZoneValues;
	[SerializeField]
	private float[] joystickRunThresholdValues;
	[SerializeField]
	private GameObject modifierKeyButtonsParent;
	[SerializeField]
	private ModifierKeyButtonPresenter ctrlKeyButtonPresenter;
	[SerializeField]
	private ModifierKeyButtonPresenter altKeyButtonPresenter;
	[SerializeField]
	private ModifierKeyButtonPresenter shiftKeyButtonPresenter;
	[SerializeField]
	private UnityEngine.UI.Button escButton;

	private readonly System.Collections.Generic.Dictionary<Gump, Point> landscapeShortcuts = new System.Collections.Generic.Dictionary<Gump, Point>();
	private readonly System.Collections.Generic.Dictionary<Gump, Point> portraitShortcuts = new System.Collections.Generic.Dictionary<Gump, Point>();

	private static bool IsShortcut(Gump gump)
	{
		return gump is UseSpellButtonGump || gump is SkillButtonGump ||
		       gump is UseAbilityButtonGump || gump is MacroButtonGump ||
		       gump is AssistantHotkeyButtonGump || gump is AssistantMacroButtonGump;
	}

	private void CaptureShortcutLayout(bool landscape)
	{
		var layout = landscape ? landscapeShortcuts : portraitShortcuts;
		// Remove disposed icons from both orientations, never resurrect deleted shortcuts.
		foreach (Gump gump in landscapeShortcuts.Keys.Where(g => g.IsDisposed || !UIManager.Gumps.Contains(g)).ToArray())
			landscapeShortcuts.Remove(gump);
		foreach (Gump gump in portraitShortcuts.Keys.Where(g => g.IsDisposed || !UIManager.Gumps.Contains(g)).ToArray())
			portraitShortcuts.Remove(gump);
		foreach (Gump gump in UIManager.Gumps)
			if (!gump.IsDisposed && IsShortcut(gump))
				layout[gump] = new Point(gump.X, gump.Y);
	}

	private void RestoreShortcutLayout(bool landscape, Rectangle previousBounds)
	{
		var layout = landscape ? landscapeShortcuts : portraitShortcuts;
		Rectangle bounds = Client.Game.Window.ClientBounds;
		var occupied = new System.Collections.Generic.List<Rectangle>();
		var shortcuts = UIManager.Gumps.Where(g => !g.IsDisposed && IsShortcut(g)).ToArray();

		// Restore user positions first. Only new-to-orientation icons need a free slot.
		foreach (Gump gump in shortcuts)
		{
			if (!layout.TryGetValue(gump, out Point point)) continue;
			gump.X = point.X;
			gump.Y = point.Y;
			gump.SetInScreen();
			occupied.Add(new Rectangle(gump.X, gump.Y, gump.Width, gump.Height));
		}
		foreach (Gump gump in shortcuts)
		{
			if (layout.ContainsKey(gump)) continue;
			int maxX = Math.Max(0, bounds.Width - gump.Width);
			int maxY = Math.Max(0, bounds.Height - gump.Height);
			gump.X = (int)Math.Round(gump.X * (double)maxX / Math.Max(1, previousBounds.Width - gump.Width));
			gump.Y = (int)Math.Round(gump.Y * (double)maxY / Math.Max(1, previousBounds.Height - gump.Height));
			gump.SetInScreen();
			Rectangle candidate = new Rectangle(gump.X, gump.Y, gump.Width, gump.Height);
			if (occupied.Any(r => r.Intersects(candidate)))
			{
				bool found = false;
				for (int y = maxY; y >= 0 && !found; y -= Math.Max(1, gump.Height + 2))
					for (int x = maxX; x >= 0 && !found; x -= Math.Max(1, gump.Width + 2))
					{
						Rectangle slot = new Rectangle(x, y, gump.Width, gump.Height);
						if (occupied.Any(r => r.Intersects(slot))) continue;
						gump.X = x;
						gump.Y = y;
						candidate = slot;
						found = true;
					}
			}
			occupied.Add(candidate);
		}
	}

	private int lastScreenWidth;
	private int lastScreenHeight;
	private bool applicationPaused;
	private bool keepingGameScreenAwake;
	private int previousSleepTimeout;

	private void UpdateGameScreenSleep()
	{
		// Keep the display awake only while the mobile client is actually in the world.
		// Restore the previous timeout instead of changing system-wide settings.
		bool shouldKeepAwake = Application.isMobilePlatform && isActiveAndEnabled &&
			!applicationPaused && Client.Game?.Scene is GameScene && NetClient.Socket.IsConnected;
		if (shouldKeepAwake)
		{
			if (keepingGameScreenAwake)
				return;
			previousSleepTimeout = Screen.sleepTimeout;
			Screen.sleepTimeout = SleepTimeout.NeverSleep;
			keepingGameScreenAwake = true;
		}
		else
		{
			RestoreGameScreenSleep();
		}
	}

	private void RestoreGameScreenSleep()
	{
		if (!keepingGameScreenAwake)
			return;
		Screen.sleepTimeout = previousSleepTimeout;
		keepingGameScreenAwake = false;
	}
	
	public Action<string> OnError;
	public Action OnExiting;
	public Action<bool> SceneChanged;

	private void Awake()
	{
		UserPreferences.ScaleSize.ValueChanged += OnCustomScaleSizeChanged;
		UserPreferences.ForceUseXbr.ValueChanged += OnForceUseXbrChanged;
		UserPreferences.ShowCloseButtons.ValueChanged += OnShowCloseButtonsChanged;
		UserPreferences.UseMouseOnMobile.ValueChanged += OnUseMouseOnMobileChanged;
		UserPreferences.TargetFrameRate.ValueChanged += OnTargetFrameRateChanged;
        UserPreferences.TextureFiltering.ValueChanged += UpdateTextureFiltering;
		UserPreferences.JoystickDeadZone.ValueChanged += OnJoystickDeadZoneChanged;
		UserPreferences.JoystickRunThreshold.ValueChanged += OnJoystickRunThresholdChanged;
		UserPreferences.ContainerItemSelection.ValueChanged += OnContainerItemSelectionChanged;
		UserPreferences.ShowModifierKeyButtons.ValueChanged += OnShowModifierKeyButtonsChanged;
		UserPreferences.EnableAssistant.ValueChanged += OnEnableAssistantChanged;
		UserPreferences.EnlargeSmallButtons.ValueChanged += OnEnlargeSmallButtonsChanged;
		OnCustomScaleSizeChanged(UserPreferences.ScaleSize.CurrentValue);
		OnForceUseXbrChanged(UserPreferences.ForceUseXbr.CurrentValue);
		OnShowCloseButtonsChanged(UserPreferences.ShowCloseButtons.CurrentValue);
		OnUseMouseOnMobileChanged(UserPreferences.UseMouseOnMobile.CurrentValue);
		OnTargetFrameRateChanged(UserPreferences.TargetFrameRate.CurrentValue);
		UpdateTextureFiltering(UserPreferences.TextureFiltering.CurrentValue);
		OnJoystickDeadZoneChanged(UserPreferences.JoystickDeadZone.CurrentValue);
		OnJoystickRunThresholdChanged(UserPreferences.JoystickRunThreshold.CurrentValue);
		OnContainerItemSelectionChanged(UserPreferences.ContainerItemSelection.CurrentValue);
		OnShowModifierKeyButtonsChanged(UserPreferences.ShowModifierKeyButtons.CurrentValue);
		OnEnableAssistantChanged(UserPreferences.EnableAssistant.CurrentValue);
		OnEnlargeSmallButtonsChanged(UserPreferences.EnlargeSmallButtons.CurrentValue);
		
		escButton.onClick.AddListener(OnEscButtonClicked);
	}

	private void OnDisable()
	{
		RestoreGameScreenSleep();
		if (modifierKeyButtonsParent != null)
		{
			modifierKeyButtonsParent.SetActive(false);
		}
	}

	private void OnEscButtonClicked()
	{
		if (Client.Game != null)
		{
			Client.Game.EscOverride = true;
		}
	}

	public void OpenDungeonTravel()
	{
		if (Client.Game?.Scene is GameScene && NetClient.Socket.IsConnected)
		{
			GameActions.Say(DungeonTravelCommand);
		}
	}

	public void OpenAutoHunt()
	{
		if (Client.Game?.Scene is GameScene && NetClient.Socket.IsConnected)
		{
			World world = Client.Game.UO.World;
			AutoHuntGump existing = UIManager.GetGump<AutoHuntGump>();
			if (existing == null)
			{
				UIManager.Add(new AutoHuntGump(world));
			}
			else
			{
				existing.BringOnTop();
			}
		}
	}

	private void OnEnlargeSmallButtonsChanged(int currentValue)
	{
		var enlarge = currentValue == (int) PreferenceEnums.EnlargeSmallButtons.On;
		if (UIManager.Gumps == null)
		{
			return;
		}
		foreach (var control in UIManager.Gumps)
		{
			ToggleSmallButtonsSize(control, enlarge);
		}
	}

	private void ToggleSmallButtonsSize(Control control, bool enlarge)
	{
		if (control is Button button)
		{
			button.ToggleSize(enlarge);
		}
		foreach (var child in control.Children)
		{
			ToggleSmallButtonsSize(child, enlarge);
		}
	}

	private void OnEnableAssistantChanged(int enableAssistantCurrentValue)
	{
//#if ENABLE_INTERNAL_ASSISTANT
		if (UserPreferences.EnableAssistant.CurrentValue == (int) PreferenceEnums.EnableAssistant.On && Client.Game != null)
		{
			if (Plugin.LoadInternalAssistant())
			{
				//If we're already in the GameScene, trigger OnConnected callback since the Assistant won't receive it and
				//because it's needed for initialization
				if (Client.Game.Scene is GameScene)
				{
					Plugin.OnConnected();
				}
			}
			else if (Client.Game.Scene is GameScene)
			{
				// bring Assistant gump to top of UI when the Assistant is re-enabled
				UIManager.GetGump<AssistantGump>()?.BringOnTop();
			}
		}
//#endif
	}

	private void OnShowModifierKeyButtonsChanged(int currentValue)
	{
		if (Client.Game != null)
		{
			modifierKeyButtonsParent.SetActive(currentValue == (int) PreferenceEnums.ShowModifierKeyButtons.On);
		}
	}

	private void OnForceUseXbrChanged(int currentValue)
	{
		if (ProfileManager.CurrentProfile != null)
		{
			ProfileManager.CurrentProfile.UseXBR = currentValue == (int) PreferenceEnums.ForceUseXbr.On;
		}
	}

	private void OnContainerItemSelectionChanged(int currentValue)
	{
		ItemGump.PixelCheck = currentValue == (int) PreferenceEnums.ContainerItemSelection.Fine;
	}

	private void OnJoystickRunThresholdChanged(int currentValue)
	{
		if (Client.Game?.Scene is GameScene gameScene)
		{
			gameScene.JoystickRunThreshold = joystickRunThresholdValues[UserPreferences.JoystickRunThreshold.CurrentValue];
		}
	}

	private void OnJoystickDeadZoneChanged(int currentValue)
	{
		movementJoystick.deadZone = joystickDeadZoneValues[currentValue];
	}

	private static void OnTargetFrameRateChanged(int frameRate)
	{
        if (frameRate == (int)TargetFrameRates.InGameFPS)
			frameRate = Settings.GlobalSettings.FPS;

        Application.targetFrameRate = frameRate;
	}
    
	private void UpdateTextureFiltering(int textureFiltering)
	{
		var filterMode = (FilterMode) textureFiltering;
        Texture2D.defaultFilterMode = filterMode;
		if (Client.Game != null)
		{
			var textures = FindObjectsOfType<Texture>();
			foreach (var t in textures)
			{
				t.filterMode = filterMode;
			}
			Client.Game.GraphicsDevice.Textures[1].UnityTexture.filterMode = FilterMode.Point;
			Client.Game.GraphicsDevice.Textures[2].UnityTexture.filterMode = FilterMode.Point;
			//Client.Game.GraphicsDevice.Textures[3].UnityTexture.filterMode = FilterMode.Point;
		}
	}
	
	private void OnUseMouseOnMobileChanged(int useMouse)
	{
		UpdateMovementJoystick();
	}

	private void OnCustomScaleSizeChanged(int customScaleSize)
	{
		ApplyScalingFactor();
	}
	
	private void OnShowCloseButtonsChanged(int showCloseButtons)
	{
		Gump.CloseButtonsEnabled = showCloseButtons != 0;
        
		foreach (var control in UIManager.Gumps)
		{
			if (control is Gump gump)
			{
				gump.UpdateCloseButton();
			}
		}
	}

	private void Update()
	{
		UpdateGameScreenSleep();
		if (Client.Game == null)
			return;

		if (lastScreenWidth != Screen.width || lastScreenHeight != Screen.height)
		{
			bool mobileWorld = Application.isMobilePlatform && Client.Game.Scene is GameScene;
			bool previousLandscape = lastScreenWidth >= lastScreenHeight;
			bool nextLandscape = Screen.width >= Screen.height;
			Rectangle previousBounds = Client.Game.Window.ClientBounds;
			if (mobileWorld && lastScreenWidth > 0 && lastScreenHeight > 0)
				CaptureShortcutLayout(previousLandscape);

			lastScreenWidth = Screen.width;
			lastScreenHeight = Screen.height;
			Client.Game.Window.ClientBounds = new Rectangle(0, 0, Screen.width, Screen.height);
			ApplyScalingFactor();
			if (Application.isMobilePlatform)
			{
				if (mobileWorld)
				{
					Client.Game.ResetMobileInputAfterPause();
					RestoreShortcutLayout(nextLandscape, previousBounds);
				}
				foreach (Gump gump in UIManager.Gumps)
				{
					if (!gump.IsDisposed && (!mobileWorld || !IsShortcut(gump)))
						gump.SetInScreen();
				}
			}
		}

		if (forceEnterWorld && Client.Game.Scene is LoginScene)
		{
			ProfileManager.Load("fakeserver", "fakeaccount", "fakecharacter");
			Client.Game.UO.World.Mobiles.Add(Client.Game.UO.World.Player = new PlayerMobile(Client.Game.UO.World, 0));
			Client.Game.UO.World.MapIndex = 0;
			Client.Game.UO.World.Player.X = 1443;
			Client.Game.UO.World.Player.Y = 1677;
			Client.Game.UO.World.Player.Z = 0;
			Client.Game.UO.World.Player.UpdateScreenPosition();
			Client.Game.UO.World.Player.AddToTile();
			Client.Game.SetScene(new GameScene(Client.Game.UO.World));
		}

		float deltaTime = UnityEngine.Time.deltaTime;
		//Is this necessary? Wouldn't it slow down the game even further when it dips below 20 FPS?
        if(deltaTime > 0.050f)
        {
            deltaTime = 0.050f;
        }

        if (Client.Game.Scene is GameScene gameScene)
        {
            UpdateMovementJoystick();
            var input = movementJoystick.isActiveAndEnabled ? movementJoystick.Input : UnityEngine.Vector2.zero;
            if (input != UnityEngine.Vector2.zero)
                Client.Game.UO.World?.AutoHuntManager?.NotifyManualInput();
            gameScene.JoystickInput = new Microsoft.Xna.Framework.Vector2(input.x, -input.y);
        }

        var keymod = SDL.SDL_Keymod.KMOD_NONE;
        if (ctrlKeyButtonPresenter.ToggledOn)
        {
	        keymod |= SDL.SDL_Keymod.KMOD_CTRL;
        }
        if (altKeyButtonPresenter.ToggledOn)
        {
	        keymod |= SDL.SDL_Keymod.KMOD_ALT;
        }
        if (shiftKeyButtonPresenter.ToggledOn)
        {
	        keymod |= SDL.SDL_Keymod.KMOD_SHIFT;
        }

        Client.Game.KeymodOverride = keymod;
        Client.Game.Tick(deltaTime);
	}

	private void OnApplicationPause(bool paused)
	{
		applicationPaused = paused;
		UpdateGameScreenSleep();
		if (paused)
		{
			Client.Game?.UO?.World?.AutoHuntManager?.CancelManualAttackSpell();
			Client.Game?.UO?.World?.AutoHuntManager?.Pause("앱이 백그라운드로 전환되었습니다");
			Client.Game?.ResetMobileInputAfterPause();
			ProfileManager.SaveAutomationSettingsIfChanged(immediate: true);
		}
	}

	private void OnPostRender()
    {
	    if (Client.Game == null)
		    return;

	    GL.LoadPixelMatrix( 0, Screen.width, Screen.height, 0 );
	    
        // MobileUO: turning off graphics draw texture flag - this fixes some rendering issues where tiles are flipped
		Client.Game.Batcher.UseGraphicsDrawTexture = false;//useGraphicsDrawTexture;
        Client.Game.DrawUnity(UnityEngine.Time.deltaTime);

        forceEnterWorld = false;
    }

    public void StartGame(ServerConfiguration config)
    {
	    CUOEnviroment.ExecutablePath = config.GetPathToSaveFiles();

	    //Load and adjust settings
	    var settingsFilePath = Settings.GetSettingsFilepath();
        if (File.Exists(settingsFilePath))
	    {
		    Settings.GlobalSettings = JsonConvert.DeserializeObject<Settings>(File.ReadAllText(settingsFilePath));
	    }
	    else
	    {
		    Settings.GlobalSettings = JsonConvert.DeserializeObject<Settings>(Resources.Load<TextAsset>("settings").text);
	    }

	    // Keep translated UI resources separate from the shard's four-byte language setting.
	    var uiLanguage = string.IsNullOrWhiteSpace(Settings.GlobalSettings.UiLanguage)
		    ? "ko-KR"
		    : Settings.GlobalSettings.UiLanguage;
	    try
	    {
		    CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(uiLanguage);
		    CultureInfo.DefaultThreadCurrentUICulture = CultureInfo.CurrentUICulture;
	    }
	    catch (CultureNotFoundException)
	    {
		    CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("ko-KR");
		    CultureInfo.DefaultThreadCurrentUICulture = CultureInfo.CurrentUICulture;
	    }

	    // Existing installations with no language selected receive Korean client data.
	    if (string.IsNullOrWhiteSpace(Settings.GlobalSettings.Language))
	    {
		    Settings.GlobalSettings.Language = "KOR";
	    }

	    Settings.GlobalSettings.IP = config.UoServerUrl;
	    Settings.GlobalSettings.Port = ushort.Parse(config.UoServerPort);
	    
	    //Reset static encryption type variable
		// MobileUO: TODO: does this need to be re-added?
	    //NetClient.Socket.Encryption.Type = EncryptionType.NONE;
	    Settings.GlobalSettings.Encryption = (byte) (config.UseEncryption ? 1 : 0);

	    //Empty the plugins array because no plugins are working at the moment
	    Settings.GlobalSettings.Plugins = new string[0];
	    
		// MobileUO: this was removed in CUO 1.1.0.x
	    //If connecting to UO Outlands, set shard type to 2 for outlands
	    //Settings.GlobalSettings.ShardType = config.UoServerUrl.ToLower().Contains("uooutlands") ? 2 : 0;

	    //Try to detect old client version to set ShardType to 1, for using StatusGumpOld. Otherwise, it's possible
	    //to get null-refs in StatusGumpModern.
	    //if (ClientVersionHelper.IsClientVersionValid(config.ClientVersion, out var clientVersion))
	    //{
		   // if (clientVersion < ClientVersion.CV_308Z)
		   // {
			  //  Settings.GlobalSettings.ShardType = 1;
		   // }
	    //}
	    
	    //CUOEnviroment.IsOutlands = Settings.GlobalSettings.ShardType == 2;

	    Settings.GlobalSettings.ClientVersion = config.ClientVersion;
	    
	    if (Application.isMobilePlatform == false && string.IsNullOrEmpty(config.ClientPathForUnityEditor) == false)
	    {
		    Settings.GlobalSettings.UltimaOnlineDirectory = config.ClientPathForUnityEditor;
	    }
	    else
	    {
		    Settings.GlobalSettings.UltimaOnlineDirectory = config.GetPathToSaveFiles();
	    }

	    //This flag is tied to whether the GameCursor gets drawn, in a convoluted way
	    //On mobile platform, set this flag to true to prevent the GameCursor from being drawn
	    Settings.GlobalSettings.RunMouseInASeparateThread = Application.isMobilePlatform;

	    //Some mobile specific overrides need to be done on the Profile but they can only be done once the Profile has been loaded
	    ProfileManager.ProfileLoaded += OnProfileLoaded;

	    // Add an audio source and tell the media player to use it for playing sounds
	    Log.Start( LogTypes.All );

	    try
	    {
		    Client.SceneChanged += OnSceneChanged;
			// MobileUO: TODO: will passing null be a problem?
		    Client.Run(null);
//#if ENABLE_INTERNAL_ASSISTANT
		    if (UserPreferences.EnableAssistant.CurrentValue == (int) PreferenceEnums.EnableAssistant.On)
		    {
			    Plugin.LoadInternalAssistant();
		    }
//#endif
		    Client.Game.Exiting += OnGameExiting;
		    ApplyScalingFactor();

		    if (UserPreferences.ShowModifierKeyButtons.CurrentValue == (int) PreferenceEnums.ShowModifierKeyButtons.On)
		    {
			    modifierKeyButtonsParent.SetActive(true);
		    }
		}
        catch (Exception e)
	    {
		    Console.WriteLine(e);
		    OnError?.Invoke(e.ToString());
	    }
    }

    public static void Login()
    {
	    if (Client.Game == null || !(Client.Game.Scene is LoginScene loginScene) || loginScene.CurrentLoginStep != LoginSteps.Main)
	    {
		    return;
	    }
	    var loginGump = UIManager.Gumps.FirstOrDefault(g => g is LoginGump) as LoginGump;
	    loginGump?.OnButtonClick((int) LoginGump.Buttons.NextArrow);
    }

    // MobileUO: add a way to quit from Login when a shard doesn't have a Quit button in the login gump
    public static void Quit()
    {
        if (Client.Game == null || !(Client.Game.Scene is LoginScene loginScene) || loginScene.CurrentLoginStep != LoginSteps.Main)
        {
            return;
        }

        Client.Game.Exit();
    }

    private void OnProfileLoaded()
    {
	    //Disable auto move on mobile platform
	    ProfileManager.CurrentProfile.DisableAutoMove = Application.isMobilePlatform;
	    //Prevent stack split gump from appearing on mobile
	    //ProfileManager.Current.HoldShiftToSplitStack = Application.isMobilePlatform;
	    //Scale items inside containers by default on mobile (won't have any effect if container scale isn't changed)
	    ProfileManager.CurrentProfile.ScaleItemsInsideContainers = Application.isMobilePlatform;
	    OnForceUseXbrChanged(UserPreferences.ForceUseXbr.CurrentValue);
    }

    private void OnSceneChanged()
    {
	    UpdateGameScreenSleep();
	    landscapeShortcuts.Clear();
	    portraitShortcuts.Clear();
	    ApplyScalingFactor();
	    UpdateMovementJoystick();
	    var isGameScene = Client.Game.Scene is GameScene;
	    SceneChanged?.Invoke(isGameScene);
	    if (isGameScene)
	    {
		    OnJoystickRunThresholdChanged(UserPreferences.JoystickRunThreshold.CurrentValue);
	    }
    }

    private void UpdateMovementJoystick()
    {
        bool editingAutomation = Application.isMobilePlatform &&
            (UIManager.GetGump<MobileQuickPickerGump>() != null ||
             UIManager.GetGump<AutoHuntSpellPickerGump>() != null ||
             UIManager.GetGump<AutoHuntSkillPickerGump>() != null ||
             UIManager.GetGump<AutoHuntActionConditionsGump>() != null ||
             UIManager.GetGump<MobileSpellDeleteGump>() != null);
        bool visible = (Application.isMobilePlatform || showMovementJoystickOnNonMobilePlatforms)
            && Client.Game != null && Client.Game.Scene is GameScene
            && UserPreferences.UseMouseOnMobile.CurrentValue == 0 && !editingAutomation;
        if (movementJoystick.gameObject.activeSelf != visible)
            movementJoystick.gameObject.SetActive(visible);
    }

    private void ApplyScalingFactor()
    {
	    var scale = 1f;

	    if (Client.Game == null)
	    {
		    return;
	    }

	    var gameScene = Client.Game.Scene as GameScene;
	    var isGameScene = gameScene != null;

	    if (scaleGameToFitScreen)
	    {
		    var loginScale = Mathf.Min(Screen.width / 640f, Screen.height / 480f);
		    var gameScale = Mathf.Max(1, loginScale * 0.75f);
		    scale = isGameScene ? gameScale : loginScale;
	    }

	    if (UserPreferences.ScaleSize.CurrentValue != (int) PreferenceEnums.ScaleSizes.One && isGameScene)
	    {
		    scale *= UserPreferences.ScaleSize.CurrentValue / 100f;
	    }

	    ((UnityGameWindow) Client.Game.Window).Scale = scale;
	    Client.Game.Batcher.scale = scale;
    }

    private void OnApplicationQuit()
    {
	    RestoreGameScreenSleep();
    }

    private void OnGameExiting(object sender, EventArgs e)
    {
	    RestoreGameScreenSleep();
	    Client.Game.UnloadContent();
	    Client.Game.Dispose();
	    OnExiting?.Invoke();
    }
}
