using System;
using UnityEngine;

/// <summary>
/// Stores player preferences that persist between sessions: camera rotate mode, mouse
/// sensitivity, the four volumes and the two full screen looks. Each value is saved the
/// moment it is set.
/// </summary>
public static class GameSettings
{
    /// <summary>Lowest and highest mouse sensitivity, as a multiplier on camera turning.</summary>
    public const float MinMouseSensitivity = 0.25f;
    public const float MaxMouseSensitivity = 5f;

    private const string RotateModeKey = "settings.cameraRotateMode";
    private const CameraRotateMode DefaultRotateMode = CameraRotateMode.LockedCursor;

    private const string MouseSensitivityKey = "settings.mouseSensitivity";
    private const float DefaultMouseSensitivity = 1f;

    private const string MasterVolumeKey = "settings.masterVolume";
    private const string MusicVolumeKey = "settings.musicVolume";
    private const string AmbienceVolumeKey = "settings.ambienceVolume";
    private const string SfxVolumeKey = "settings.sfxVolume";
    private const float DefaultVolume = 1f;

    private const string FlatCartoonKey = "settings.flatCartoon";
    private const string PencilSketchKey = "settings.pencilSketch";
    private const bool DefaultLook = true;

    // The sensitivity is read every frame, so it is kept here after the first read.
    // Negative means not read yet.
    private static float mouseSensitivity = -1f;

    /// <summary>Raised after the camera rotate mode has been changed and saved.</summary>
    public static event Action RotateModeChanged;

    /// <summary>Raised after any of the four volumes has been changed and saved.</summary>
    public static event Action VolumeChanged;

    /// <summary>Raised after either full screen look has been switched and saved.</summary>
    public static event Action LooksChanged;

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

    /// <summary>
    /// Multiplier on how fast the mouse turns the camera, from MinMouseSensitivity to
    /// MaxMouseSensitivity, 1 by default. Setting it saves it at once.
    /// </summary>
    public static float MouseSensitivity
    {
        get
        {
            if (mouseSensitivity < 0f)
            {
                mouseSensitivity = Mathf.Clamp(PlayerPrefs.GetFloat(MouseSensitivityKey, DefaultMouseSensitivity),
                                               MinMouseSensitivity, MaxMouseSensitivity);
            }

            return mouseSensitivity;
        }
        set
        {
            value = Mathf.Clamp(value, MinMouseSensitivity, MaxMouseSensitivity);
            if (Mathf.Approximately(value, MouseSensitivity))
            {
                return;
            }

            mouseSensitivity = value;
            PlayerPrefs.SetFloat(MouseSensitivityKey, value);
            PlayerPrefs.Save();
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

    /// <summary>Whether the flat cartoon full screen look is on. On by default. Setting it saves it at once.</summary>
    public static bool FlatCartoon
    {
        get { return GetLook(FlatCartoonKey); }
        set { SetLook(FlatCartoonKey, value); }
    }

    /// <summary>Whether the pencil sketch full screen look is on. On by default. Setting it saves it at once.</summary>
    public static bool PencilSketch
    {
        get { return GetLook(PencilSketchKey); }
        set { SetLook(PencilSketchKey, value); }
    }

    // Reads a saved look switch. PlayerPrefs has no bool, so 1 is on and 0 is off.
    private static bool GetLook(string key)
    {
        return PlayerPrefs.GetInt(key, DefaultLook ? 1 : 0) != 0;
    }

    // Saves a look switch when it differs from the stored one and tells the listeners.
    private static void SetLook(string key, bool value)
    {
        if (value == GetLook(key))
        {
            return;
        }

        PlayerPrefs.SetInt(key, value ? 1 : 0);
        PlayerPrefs.Save();
        LooksChanged?.Invoke();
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