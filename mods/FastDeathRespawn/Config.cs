using RedLoader;

namespace FastDeathRespawn;

public static class Config
{
    public static ConfigCategory Category { get; } =
        ConfigSystem.CreateFileCategory("FastDeathRespawn", "Fast Death & Respawn", "FastDeathRespawn.cfg");

    public static ConfigEntry<bool> SkipDeathAnim { get; } =
        Category.CreateEntry("skip_death_anim", true, "Skip Death Animation",
            "Skips the collapse delay and multiplayer death animation before respawn.");

    public static ConfigEntry<bool> SkipWakeupAnim { get; } =
        Category.CreateEntry("skip_wakeup_anim", true, "Skip Wake-Up Animation",
            "Skips the black screen wait and wake-up cutscenes (effigy, cave spittle, underwater, bodies, coffin, beach).");

    public static ConfigEntry<bool> AutoCutRope { get; } =
        Category.CreateEntry("auto_cut_rope", true, "Auto Cut Rope / Breakout",
            "Automatically cuts the rope or breaks free on respawn without pressing or holding E.");

    public static ConfigEntry<bool> SkipReviveAnim { get; } =
        Category.CreateEntry("skip_revive_anim", true, "Skip Friend Revive Animation",
            "Instantly stands up when revived by a teammate in multiplayer.");

    public static ConfigEntry<bool> SkipBagPickupAnim { get; } =
        Category.CreateEntry("skip_bag_pickup_anim", true, "Skip Bag Pickup Animation",
            "Instantly retrieves your dropped inventory bag after death without playing the pickup animation.");

    public static ConfigEntry<bool> RespawnNearDeath { get; } =
        Category.CreateEntry("respawn_near_death", true, "Respawn Near Death Location",
            "Respawns at the nearest safe spot to where you died instead of a cannibal camp.");

    public static ConfigEntry<bool> KeepInventoryOnDeath { get; } =
        Category.CreateEntry("keep_inventory_on_death", true, "Keep Inventory on Death",
            "Keeps all items in your inventory on respawn without dropping a backpack.");

    public static ConfigEntry<bool> KeepHeldItemsOnDeath { get; } =
        Category.CreateEntry("keep_held_items_on_death", true, "Restore Held Items on Respawn",
            "Re-equips the exact items you were holding in your hands before dying.");

    public static ConfigEntry<bool> SkipMpDownedWait { get; } =
        Category.CreateEntry("skip_mp_downed_wait", false, "Skip Downed Revive Window (MP)",
            "Immediately respawns when downed in multiplayer instead of waiting for teammates to revive you.");

    public static void Init()
    {
        // Trigger static initializer so all entries exist before SettingsRegistry reads them.
        _ = SkipDeathAnim.Value;
    }
}
