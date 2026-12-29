using UnityEngine;

namespace Afareet.Vehicle.Handling
{
    /// <summary>Player handling-authority preference and equipped-vehicle
    /// tuning selection. Authority defaults on; pause toggle persists it.</summary>
    public static class HandlingActivation
    {
        public const string AuthorityPlayerPrefsKey = "afareet.handling.authority.v1";
        public static bool AuthorityEnabled =>
            PlayerPrefs.GetInt(AuthorityPlayerPrefsKey, 1) == 1;
        public static void SetAuthorityEnabled(bool enabled)
        {
            PlayerPrefs.SetInt(AuthorityPlayerPrefsKey, enabled ? 1 : 0);
            PlayerPrefs.Save();
        }
        public static CarClassTuningProfile ProfileForEquippedVehicle(string equippedVehicleId)
        {
            // Catalog: hero_starter is balanced Street; boss unlock
            // djinn_spirit is the Super-class spirit car. Unknown ids use
            // starter tuning rather than failing spawn.
            return CarClassTuningProfile.ForClass(
                equippedVehicleId == "djinn_spirit" ? CarClass.Super : CarClass.Street);
        }
    }
}
