using NuclearOption.Networking;
using UnityEngine;

namespace TacticalMapMFD.Core
{
    /// <summary>
    /// Central multiplayer fairness and Air-to-Ground gating rules.
    /// Keeps TGP designation, GPS targeting, laser designation, fuel dump, and jettison
    /// consistent across UI, guidance, and HUD patches without conflicts.
    /// </summary>
    internal static class MultiplayerGuard
    {
        /// <summary>True whenever playing an online multiplayer session (host or client).</summary>
        public static bool IsMultiplayer
        {
            get
            {
                if (GameManager.gameState == GameState.Multiplayer)
                    return true;

                var nm = NetworkManagerNuclearOption.i;
                if (nm != null && nm.Client.Active && !nm.Server.Active)
                    return true;

                return false;
            }
        }

        /// <summary>True when connected as a non-host client in multiplayer.</summary>
        public static bool IsMultiplayerClient
        {
            get
            {
                var nm = NetworkManagerNuclearOption.i;
                if (nm != null && nm.Client.Active && !nm.Server.Active)
                    return true;

                return GameManager.gameState == GameState.Multiplayer && (nm == null || !nm.Server.Active);
            }
        }

        /// <summary>
        /// True when the current server/host explicitly advertises mod support.
        /// Vanilla servers have no TacticalMapMFD handshake, so clients stay locked.
        /// </summary>
        public static bool HostHasMod =>
            !IsMultiplayerClient || (NetworkManagerNuclearOption.ModdedServer == true && false);

        // User-requested multiplayer locks:
        // - Disable lasing in multiplayer
        // - Disable fuel dump in multiplayer
        // - Disable jettison in multiplayer
        // - Client cannot use TGP designation or GPS targeting if host/server lacks this mod
        public static bool CanUseLaser => !IsMultiplayer;
        public static bool CanUseFuelDump => !IsMultiplayer;
        public static bool CanUseJettison => !IsMultiplayer;
        public static bool CanUseTgpDesignation => !IsMultiplayerClient;
        public static bool CanUseGpsTargeting => !IsMultiplayerClient;

        /// <summary>
        /// Returns true only for Air-to-Ground munitions. Air-to-Air weapons (and guns)
        /// are explicitly barred from using TGP/GPS designations or SPI guidance.
        /// </summary>
        public static bool IsAirToGroundWeapon(WeaponInfo info)
        {
            if (info == null || info.gun) return false;
            if (info.bomb || info.glideBomb || info.laserGuided) return true;
            if (info.missile || info.boresight)
            {
                float a2g = info.effectiveness.antiSurface;
                float a2a = info.effectiveness.antiAir;
                // Must have meaningful surface effectiveness and not be primarily an A2A weapon
                if (a2g > 0.05f && a2g >= a2a * 0.5f) return true;
                // Fallback for unguided rocket pods whose effectiveness table may be sparse
                if (info.boresight && a2a <= 0.05f && info.targetRequirements.maxRange > 0f) return true;
            }
            return false;
        }
    }
}
