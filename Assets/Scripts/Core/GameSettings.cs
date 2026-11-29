using System;
using UnityEngine;

/// <summary>
/// Stores player preferences that persist between sessions.
/// </summary>
public static class GameSettings
{
    private const string RotateModeKey = "settings.cameraRotateMode";
    private const CameraRotateMode DefaultRotateMode = CameraRotateMode.LockedCursor;

    private const string MasterVolumeKey = "settings.masterVolume";
    private const string MusicVolumeKey = "settings.musicVolume";
    private const string AmbienceVolumeKey = "settings.ambienceVolume";
    private const string SfxVolumeKey = "settings.sfxVolume";
    private const float DefaultVolume = 1f;

    /// <summary>Raised after the camera rotate mode has been changed and saved.</summary>
    public static event Action RotateModeChanged;

    /// <summary>Raised after any of the four volumes has been changed and saved.</summary>
    public static event Action VolumeChanged;

    /// <summary>How the player rotates the camera. Setting it saves the value immediately.</summary>
    public static CameraRotateMode RotateMode
    {
        get
        {
            int stored = PlayerPrefs.GetInt(RotateModeKey, (int)DefaultRotateMode);
            return Enum.IsDefined(typeof(CameraRotateMode), stored)
                ? (CameraRotateMode)stored
                : DefaultRotateMode;
        }
        set
        {
            if (value == RotateMode)
            {
                return;
            }

            PlayerPrefs.SetInt(RotateModeKey, (int)value);
            PlayerPrefs.Save();
            RotateModeChanged?.Invoke();
        }
    }

    /// <summary>Volume of everything, from 0 (silent) to 1 (full). Setting it saves it at once.</summary>
    public static float MasterVolume
    {
        get { return GetVolume(MasterVolumeKey); }
        set { SetVolume(MasterVolumeKey, value); }
    }

    /// <summary>Volume of the music, from 0 to 1.</summary>
    public static float MusicVolume
    {
        get { return GetVolume(MusicVolumeKey); }
        set { SetVolume(MusicVolumeKey, value); }
    }

    /// <summary>Volume of the ambient loops of the personalities, from 0 to 1.</summary>
    public static float AmbienceVolume
    {
        get { return GetVolume(AmbienceVolumeKey); }
        set { SetVolume(AmbienceVolumeKey, value); }
    }

    /// <summary>Volume of the sound effects, from 0 to 1.</summary>
    public static float SfxVolume
    {
        get { return GetVolume(SfxVolumeKey); }
        set { SetVolume(SfxVolumeKey, value); }
    }

    // Reads a saved volume and keeps it between 0 and 1.
    private static float GetVolume(string key)
    {
        return Mathf.Clamp01(PlayerPrefs.GetFloat(key, DefaultVolume));
    }

    // Saves a volume when it differs from the stored one and tells the listeners.
    private static void SetVolume(string key, float value)
    {
        value = Mathf.Clamp01(value);
        if (Mathf.Approximately(value, GetVolume(key)))
        {
            return;
        }

        PlayerPrefs.SetFloat(key, value);
        PlayerPrefs.Save();
        VolumeChanged?.Invoke();
    }
}