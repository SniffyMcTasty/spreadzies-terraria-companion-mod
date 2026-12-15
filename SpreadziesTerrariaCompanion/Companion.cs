using System.ComponentModel;
using Microsoft.Xna.Framework;
using SpreadziesTerrariaCompanion.Bridge;
using Terraria;
using Terraria.GameContent;
using Terraria.GameInput;
using Terraria.ID;
using Terraria.Localization;
using Terraria.ModLoader;
using Terraria.ModLoader.Config;
using Terraria.UI;

namespace SpreadziesTerrariaCompanion;

public sealed class Companion : Mod
{
    internal ModKeybind Open = null!, Revoke = null!;
    internal const string OpenDefault = "End", RevokeDefault = "F9";
    private string? dashboardUrl;
    internal bool PanelVisible { get; private set; }
    internal Listener? Server;
    internal State? Data;
    private SecurityWatch? security;
    private Task? checking;
    private bool inWorld;
    private ItemCapture? capture;

    internal void ChangeWorld(bool entered)
    {
        // Always retire the previous listener, even if its world exit hook was missed.
        Disconnect();
        inWorld = entered;
    }

    public override void Load()
    {
        ChangeWorld(false);
        Open = KeybindLoader.RegisterKeybind(this, "Open", OpenDefault);
        Revoke = KeybindLoader.RegisterKeybind(this, "Revoke", RevokeDefault);
    }

    internal void Disconnect()
    {
        PanelVisible = false;
        dashboardUrl = null;
        checking = null;
        security?.Dispose();
        security = null;
        Server?.Dispose();
        Server = null;
        Data = null;
        capture = null;
    }

    public override void Unload() => ChangeWorld(false);

    internal static string Text(string key, params object[] args) =>
        Language.GetTextValue("Mods.SpreadziesTerrariaCompanion." + key, args);

    internal void UpdateConnection()
    {
        if (security == null) return;
        if (checking is { IsCompleted: false }) return;
        if (!security.Allowed)
        {
            string message = security switch
            {
                { EmergencyStop: true } => "EmergencyStop",
                { SessionExpired: true } => "SessionExpired",
                _ => "SecurityBlocked"
            };
            Disconnect();
            Main.NewText(Text(message), Color.OrangeRed);
            return;
        }
        if (checking != null)
        {
            checking = null;
            StartListener();
        }
        if (PanelVisible && Server?.Pairing is { Paired: false, Code: null })
            Disconnect();
    }

    internal void UpdateCatalog()
    {
        if (Data is not { } data || data.Items is not (null, false) || Server?.Pairing.Paired != true) return;
        try
        {
            capture ??= new ItemCapture();
            if (capture.Advance() is not { } catalog) return;
            data.PublishCatalog(catalog);
        }
        catch (Exception e)
        {
            // Catalog failures must not interrupt the existing world connection.
            data.PublishCatalog(null);
            Logger.Warn($"Could not capture item catalog ({e.GetType().Name}).");
        }
        capture = null;
    }

    internal void ClosePanel()
    {
        if (!PanelVisible) return;
        PanelVisible = false;
        if (Server == null || Server.CancelIfUnpaired()) Disconnect();
    }

    internal void TogglePanel()
    {
        if (!inWorld || Main.gameMenu) return;
        if (PanelVisible)
        {
            ClosePanel();
            return;
        }
        UpdateConnection();
        if (Server?.Pairing.Paired == true)
        {
            PanelVisible = true;
            return;
        }
        var config = ModContent.GetInstance<ConnectionConfig>();
        if (!config.Enabled) { Main.NewText(Text("Disabled")); return; }
        var watch = new SecurityWatch(Path.Combine(Main.SavePath, "SpreadziesTerrariaCompanion"));
        security = watch;
        PanelVisible = true;
        checking = Task.Run(watch.Start);
    }

    private void StartListener()
    {
        var config = ModContent.GetInstance<ConnectionConfig>();
        if (!inWorld || Main.gameMenu || !config.Enabled || security == null) { Disconnect(); return; }
        try
        {
            var origin = config.Target switch
            {
                Destination.Local => Listener.Development,
                Destination.Private => config.PrivateOrigin,
                Destination.Production => Listener.Production,
                _ => throw new ArgumentException()
            };
            Data = new(new(State.Protocol, Version.ToString(), Main.versionNumber, BuildInfo.tMLVersion.ToString(),
                [.. ModLoader.Mods.Select(m => new Entry(m.Name, m.DisplayNameClean, m.Version.ToString()))]));
            Data.Publish(GameSystem.Capture());
            Server = new(Data, origin, config.Port, security);
            dashboardUrl = $"{origin}/en/dashboard/#port={Server.Address.Port}";
            PanelVisible = true;
        }
        catch (Exception e)
        {
            Disconnect();
            Logger.Warn($"Companion launch failed ({e.GetType().Name}). Check origin, port and browser.");
            Main.NewText(Text("Failed"), Color.Orange);
        }
    }
    internal void OpenDashboard(Action<string> openWebsite)
    {
        UpdateConnection();
        if (!PanelVisible || dashboardUrl == null || Server == null) return;
        try
        {
            string? ticket = Server.IssueResumeTicket();
            openWebsite(ticket == null ? dashboardUrl : $"{dashboardUrl}&resume={ticket}");
        }
        catch (Exception e)
        {
            // Launcher errors can contain the URL. Log only the exception type.
            Logger.Warn($"Could not open the dashboard ({e.GetType().Name}).");
            Main.NewText(Text("BrowserFailed"), Color.Orange);
        }
    }
}

public enum Destination { Local, Private, Production }

public sealed class ConnectionConfig : ModConfig
{
    public override ConfigScope Mode => ConfigScope.ClientSide;
    [DefaultValue(true)] public bool Enabled = true;
    [DefaultValue(Destination.Private)] public Destination Target = Destination.Private;
    private const string DevOrigin = "https://dev.terraria-companion.spreadzies.click";
    [DefaultValue(DevOrigin)] public string PrivateOrigin = DevOrigin;
    [Range(1024, 65535), DefaultValue(18765)] public int Port = 18765;
    public override void OnChanged() => (Mod as Companion)?.Disconnect();
}

public sealed class Controls : ModPlayer
{
    public override void OnEnterWorld() => ((Companion)Mod).ChangeWorld(true);

    public override void ProcessTriggers(TriggersSet triggersSet)
    {
        var mod = (Companion)Mod;
        if (mod.Revoke.JustPressed) { mod.Disconnect(); Main.NewText(Companion.Text("Revoked")); }
        else if (mod.Open.JustPressed) mod.TogglePanel();
    }
}

public sealed class GameSystem : ModSystem
{
    private int ticks;
    private enum Button { None, Inventory, Close, Dashboard }
    private Button pressed;
    private readonly PanelPosition placement = new();
    private bool blockedHotbar;
    private static bool Obscured => Main.gameMenu || Main.ingameOptionsWindow || Main.mapFullscreen;
    private static bool CanInteract => Main.hasFocus && !PlayerInput.IgnoreMouseInterface;

    private void CancelInput()
    {
        pressed = Button.None;
        placement.Stop();
    }

    private void RestoreHotbar()
    {
        if (!blockedHotbar) return;
        Main.blockMouse = false;
        blockedHotbar = false;
    }

    public override void PostUpdateInput()
    {
        // Another interface layer can interrupt drawing before our panel runs.
        RestoreHotbar();
        if ((Main.gameMenu && Owner.Data != null) || (Main.netMode == NetmodeID.MultiplayerClient && Netplay.Disconnect))
        {
            Owner.ChangeWorld(false);
            CancelInput();
            return;
        }
        Owner.UpdateConnection();
        Owner.UpdateCatalog();
        if (Obscured || !Main.hasFocus || (pressed == Button.Inventory ? !Main.playerInventory : !Owner.PanelVisible))
            CancelInput();
    }
    private Companion Owner => (Companion)Mod;
    internal static World Capture() => new(Main.worldName,
        Main.netMode == NetmodeID.SinglePlayer ? "Single player" : "Multiplayer",
        Main.GameMode switch { 0 => "Classic", 1 => "Expert", 2 => "Master", 3 => "Journey", _ => "Unknown" },
        Main.hardMode, NPC.downedBoss1, NPC.downedBoss3, NPC.downedMoonlord);
    public override void OnWorldLoad() => Owner.ChangeWorld(false);
    public override void PreSaveAndQuit() => Owner.ChangeWorld(false);
    public override void OnWorldUnload() => Owner.ChangeWorld(false);
    public override void PostUpdateEverything()
    {
        if (Owner.Data is { } data && ++ticks >= 60) { ticks = 0; data.Publish(Capture()); }
    }

    public override void ModifyInterfaceLayers(List<GameInterfaceLayer> layers)
    {
        if (!Owner.PanelVisible && !Main.playerInventory) return;
        string anchor = Main.hideUI ? "Vanilla: Hide UI Toggle" : "Vanilla: Mouse Text";
        int index = layers.FindIndex(layer => layer.Name == anchor);
        if (index < 0) index = 0;

        // Reserve a press before inventory slots can take it, but keep the
        // panel above them and use the same geometry for drawing and input.
        Window? window = null;
        bool panelPress = false;
        if (Owner.PanelVisible)
        {
            int inventory = layers.FindIndex(layer => layer.Name == "Vanilla: Inventory");
            layers.Insert(inventory >= 0 && inventory < index ? inventory : index,
                new LegacyGameInterfaceLayer("Companion: Window input", () =>
                {
                    window = PrepareWindow(out panelPress);
                    return true;
                }, InterfaceScaleType.UI));
            index++;
        }
        layers.Insert(index, new LegacyGameInterfaceLayer("Companion: Pairing",
            () => DrawPairing(window, panelPress), InterfaceScaleType.UI));
    }

    private Window? PrepareWindow(out bool panelPress)
    {
        panelPress = false;
        if (Obscured || !Owner.PanelVisible) return null;
        if (!CanInteract) CancelInput();
        var window = MeasureWindow();
        if (!Main.mouseLeft) placement.Stop();
        if (window is not { } current || !(placement.Dragging || current.Panel.Contains(Main.MouseScreen.ToPoint())))
            return window;

        Main.LocalPlayer.mouseInterface = true;
        if (CanInteract && Main.mouseLeft)
        {
            panelPress = Main.mouseLeftRelease;
            Main.mouseLeftRelease = false;
            // The hotbar also switches slots on a held button during a drag.
            if (!Main.playerInventory && !Main.blockMouse)
            {
                blockedHotbar = true;
                Main.blockMouse = true;
            }
        }
        return window;
    }

    private bool DrawPairing(Window? window, bool panelPress)
    {
        RestoreHotbar();
        if (Obscured)
        {
            CancelInput();
            return true;
        }

        Button hovered = Button.None;
        if (Main.playerInventory && !Main.hideUI && Main.EquipPage == 0)
        {
            var position = AccessorySlotLoader.DefenseIconPosition;
            if (position.Y > 0)
            {
                var bounds = InventoryButtonBounds(position, Main.screenHeight);
                if (DrawButton(bounds, Companion.Text("InventoryButton"), Button.Inventory))
                {
                    hovered = Button.Inventory;
                    Main.hoverItemName = Companion.Text(Owner.PanelVisible ? "CloseWindow" : "OpenWindow");
                }
            }
        }
        if (Owner.PanelVisible && window is { } current)
            hovered = DrawWindow(current, hovered, panelPress);

        if (hovered != Button.None) Main.LocalPlayer.mouseInterface = true;
        HandleClick(hovered, panelPress);
        return true;
    }

    private static Rectangle InventoryButtonBounds(Vector2 lastRow, int screenHeight)
    {
        // tModLoader reports the top of the last visible row after modded slots and scrolling.
        const int slotPitch = 47;
        const int width = slotPitch * 3 - 3;
        const int height = 32;
        int x = (int)lastRow.X - 2 * slotPitch;
        int y = (int)lastRow.Y + 50;
        // On short HUDs the bottom row also contains the Settings control.
        if (y + height > screenHeight - 52)
            x -= width + 42;
        return new Rectangle(x, Math.Min(y, screenHeight - height - 4), width, height);
    }

    private void HandleClick(Button hovered, bool panelPress)
    {
        if (!CanInteract)
        {
            CancelInput();
            return;
        }
        if (Main.mouseLeft)
        {
            if (Main.mouseLeftRelease || panelPress) pressed = placement.Dragging ? Button.None : hovered;
            return;
        }

        Button clicked = pressed;
        pressed = Button.None;
        if (clicked != hovered) return;
        switch (clicked)
        {
            case Button.Inventory: Owner.TogglePanel(); break;
            case Button.Close: Owner.ClosePanel(); break;
            case Button.Dashboard: Owner.OpenDashboard(Utils.OpenToURL); break;
        }
    }

    private bool DrawButton(Rectangle bounds, string label, Button button)
    {
        bool hover = bounds.Contains(Main.MouseScreen.ToPoint());
        Color background = hover ? new Color(75, 102, 149) : new Color(50, 71, 112);
        if (button == Button.Close && hover) background = new Color(170, 62, 67);
        if (button == Button.Inventory && Owner.PanelVisible) background = new Color(48, 95, 93);
        Utils.DrawInvBG(Main.spriteBatch, bounds, background);
        float scale = Math.Min(1f, (bounds.Width - 10f) / FontAssets.MouseText.Value.MeasureString(label).X);
        Utils.DrawBorderString(Main.spriteBatch, label, bounds.Center.ToVector2(),
            hover ? Color.Gold : Color.White, scale, 0.5f, 0.5f);
        return hover;
    }

    private readonly record struct Window(Rectangle Panel, Rectangle Close, string Title, string Detail,
        string Hint, string Button, bool Checking, bool Paired, float Scale, float TitleScale, float DetailScale);

    private Window? MeasureWindow()
    {
        var font = FontAssets.MouseText.Value;
        var pairing = Owner.Server?.Pairing;
        bool checking = pairing == null;
        bool paired = pairing?.Paired == true;
        string title = Companion.Text(checking ? "Checking" : paired ? "PairedTitle" : "PairingTitle");
        string detail = "", hint = "", button = "";
        float detailScale = paired ? 1f : 1.5f;
        if (pairing is { } status)
        {
            if (!paired && status.Code == null) return null;
            detail = status.Code is { } code
                ? $"{code[..4]}   {code[4..8]}   {code[8..]}"
                : Companion.Text("PairedHint");
            hint = paired
                ? Companion.Text("RevokeHint", Owner.Revoke.GetAssignedKeys().FirstOrDefault() ?? Owner.Revoke.DisplayName.Value)
                : Companion.Text("TimeLeft", status.SecondsLeft / 60, status.SecondsLeft % 60);
            button = Companion.Text(paired ? "ReopenDashboard" : "OpenDashboard");
        }

        const int closeSize = 28;
        float titleWidth = font.MeasureString(title).X;
        float width = Math.Max(Math.Max(font.MeasureString(detail).X * detailScale, titleWidth + closeSize + 8),
            Math.Max(font.MeasureString(hint).X, font.MeasureString(button).X + 24));
        int panelWidth = Math.Min(Main.screenWidth - 16, (int)Math.Ceiling(width) + 32);
        float scale = Math.Min(1f, (panelWidth - 32f) / width);
        var mouse = Main.MouseScreen.ToPoint();
        int height = checking ? 44 : 164;
        var (x, y) = placement.Place(Main.screenWidth, Main.screenHeight, panelWidth, height,
            Main.playerInventory ? Main.instance.invBottom : 0, mouse.X, mouse.Y);
        var panel = new Rectangle(x, y, panelWidth, height);
        var close = new Rectangle(panel.Right - closeSize - 8, y + 8, closeSize, closeSize);
        float titleScale = Math.Min(scale, (close.Left - x - 24f) / titleWidth);
        return new Window(panel, close, title, detail, hint, button, checking, paired, scale, titleScale, detailScale);
    }

    private Button DrawWindow(Window window, Button hovered, bool panelPress)
    {
        var (panel, close, title, detail, hint, button, checking, paired, scale, titleScale, detailScale) = window;
        int x = panel.X, y = panel.Y;
        var mouse = Main.MouseScreen.ToPoint();
        var header = new Rectangle(x, y, close.Left - x, 40);
        if (panel.Contains(mouse) || placement.Dragging)
        {
            Main.LocalPlayer.mouseInterface = true;
            hovered = Button.None;
            Main.hoverItemName = "";
        }
        bool overHeader = header.Contains(mouse);
        if (panelPress && overHeader && CanInteract) placement.Begin(mouse.X, mouse.Y, x, y);
        Main.spriteBatch.Draw(TextureAssets.MagicPixel.Value, panel, new Color(22, 28, 45, 250));
        if ((overHeader && CanInteract) || placement.Dragging)
        {
            Main.spriteBatch.Draw(TextureAssets.MagicPixel.Value, header, new Color(50, 71, 112));
            if (!placement.Dragging) Main.hoverItemName = Companion.Text("MoveWindow");
        }
        Utils.DrawBorderString(Main.spriteBatch, title, new Vector2(x + 16, y + 10), Color.White, titleScale);
        if (DrawButton(close, "X", Button.Close))
        {
            hovered = Button.Close;
            Main.hoverItemName = Companion.Text("CloseWindow");
        }
        if (checking) return hovered;

        Utils.DrawBorderString(Main.spriteBatch, detail, new Vector2(x + 16, y + 42),
            paired ? Color.LightGreen : Color.Gold, detailScale * scale);
        Utils.DrawBorderString(Main.spriteBatch, hint, new Vector2(x + 16, y + 86), Color.White, scale);
        var launch = new Rectangle(x + 12, y + 118, panel.Width - 24, 36);
        return DrawButton(launch, button, Button.Dashboard) ? Button.Dashboard : hovered;
    }
}
