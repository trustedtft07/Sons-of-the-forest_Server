using System;
using System.Drawing;
using SonsSdk;
using SUI;

namespace FastDeathRespawn;

public class FastDeathRespawnMod : SonsMod
{
    protected override void OnInitializeMod()
    {
        Config.Init();
        HarmonyInstance.PatchAll(typeof(DeathRespawnPatches).Assembly);
        LoggerInstance.Msg(Color.LightGreen, "FastDeathRespawn initialized.");
    }

    protected override void OnSdkInitialized()
    {
        SettingsRegistry.CreateSettings(this, null, typeof(Config), false, new Action(() =>
        {
            LoggerInstance.Msg("FastDeathRespawn settings updated.");
        }));
    }

    protected override void OnSonsSceneInitialized(ESonsScene sonsScene)
    {
        DeathRespawnPatches.ClearSavedDeathState();
    }
}
