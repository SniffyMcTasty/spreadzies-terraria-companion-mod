using Terraria;
using Terraria.GameInput;
using Terraria.IO;
using Terraria.ModLoader;

namespace SpreadziesTerrariaCompanion;

public sealed class KeyboardDefaults : ModSystem
{
    private PlayerInputProfile? lastProfile;
    private Preferences? initialized;

    public override void PostUpdateInput()
    {
        var profile = PlayerInput.CurrentProfile;
        if (profile == null || ReferenceEquals(profile, lastProfile)) return;
        var bindings = profile.InputModes[InputMode.Keyboard].KeyStatus;
        if (!bindings.TryGetValue($"{Mod.Name}/Open", out var open) ||
            !bindings.TryGetValue($"{Mod.Name}/Revoke", out var revoke)) return;
        lastProfile = profile;

        // tML omits empty mod bindings when saving profiles. Remember the first visit
        // so a deliberate unbind after setup survives profile switches and restarts.
        if (initialized == null)
        {
            initialized = new Preferences(Path.Combine(Main.SavePath, "SpreadziesTerrariaCompanion", "keyboard-defaults.json"));
            initialized.Load();
        }
        if (initialized.Get(profile.Name, false)) return;
        bool changed = open.Count == 0 || revoke.Count == 0;
        if (open.Count == 0) open.Add(Companion.OpenDefault);
        if (revoke.Count == 0) revoke.Add(Companion.RevokeDefault);
        if (changed && !PlayerInput.Save())
        {
            Mod.Logger.Warn("Could not save companion keyboard defaults.");
            return;
        }
        initialized.Put(profile.Name, true);
        if (!initialized.Save()) Mod.Logger.Warn("Could not save keyboard setup completion.");
    }
}
