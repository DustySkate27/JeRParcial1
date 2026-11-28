using System;
using System.IO;
using Photon.Pun;
using UnityEngine;

public class PlayerDataManager : MonoBehaviour
{
    public static PlayerDataManager Instance { get; private set; }

    private const string FileName = "playerdata.dat";        // archivo encriptado
    private const string LegacyFileName = "playerdata.json"; // archivo viejo sin encriptar (migración)
    public const int MaxNameLength = 16;

    private PlayerData data;
    private string FilePath => Path.Combine(Application.persistentDataPath, FileName);
    private string LegacyPath => Path.Combine(Application.persistentDataPath, LegacyFileName);

    public event Action<string> OnNameChanged;
    public event Action<MiniGame, int> OnWinsChanged;

    public string PlayerName => data.playerName;

    // Se crea solo antes de cargar la primera escena
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void AutoCreate()
    {
        if (Instance != null) return;
        new GameObject("PlayerDataManager").AddComponent<PlayerDataManager>();
    }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        DontDestroyOnLoad(gameObject);

        Load();
        PhotonNetwork.NickName = data.playerName; // Photon lo sincroniza con el resto
    }

    #region Load / Save

    private void Load()
    {
        try
        {
            if (File.Exists(FilePath))
            {
                // Archivo encriptado: texto -> desencriptar -> JSON -> objeto
                string encrypted = File.ReadAllText(FilePath);

                if (SimpleEncryption.TryDecrypt(encrypted, out string json))
                {
                    data = JsonUtility.FromJson<PlayerData>(json);
                }
                else
                {
                    Debug.LogWarning("El archivo de datos está dañado o fue modificado. Se crea uno nuevo.");
                }
            }
            else if (File.Exists(LegacyPath))
            {
                // Migración: había un JSON sin encriptar de la versión anterior
                data = JsonUtility.FromJson<PlayerData>(File.ReadAllText(LegacyPath));
                Save();
                File.Delete(LegacyPath);
            }
        }
        catch (Exception e)
        {
            // JSON inválido (por ejemplo, archivo alterado): se descarta
            Debug.LogWarning($"No se pudo leer los datos, se crea un archivo nuevo: {e.Message}");
            data = null;
        }

        if (data == null)
        {
            data = new PlayerData();
        }

        if (string.IsNullOrWhiteSpace(data.playerName))
        {
            data.playerName = GenerateRandomName();
            Save();
        }
    }

    private void Save()
    {
        try
        {
            // objeto -> JSON -> encriptar -> archivo
            string json = JsonUtility.ToJson(data);
            File.WriteAllText(FilePath, SimpleEncryption.Encrypt(json));
        }
        catch (Exception e)
        {
            Debug.LogError($"No se pudo guardar los datos: {e.Message}");
        }
    }

    #endregion

    #region Name

    private string GenerateRandomName()
    {
        return $"Jugador_{UnityEngine.Random.Range(1000, 10000)}";
    }

    /// <summary>
    /// Cambia el nombre, lo guarda (encriptado) y lo sincroniza con Photon (también si ya estás en una sala).
    /// Devuelve false si el nombre no tiene ninguna letra ni número.
    /// </summary>
    public bool TrySetName(string newName)
    {
        if (string.IsNullOrWhiteSpace(newName)) return false;

        newName = newName.Trim();

        // Debe contener al menos una letra o un número
        bool hasLetterOrDigit = false;
        foreach (char c in newName)
        {
            if (char.IsLetterOrDigit(c))
            {
                hasLetterOrDigit = true;
                break;
            }
        }
        if (!hasLetterOrDigit) return false;

        if (newName.Length > MaxNameLength)
            newName = newName.Substring(0, MaxNameLength);

        if (newName == data.playerName) return true;

        data.playerName = newName;
        Save();

        PhotonNetwork.NickName = newName;
        OnNameChanged?.Invoke(newName);
        return true;
    }

    #endregion

    #region Wins

    public int GetWins(MiniGame game)
    {
        switch (game)
        {
            case MiniGame.Parkour: return data.winsParkour;
            case MiniGame.Laser: return data.winsLaser;
            case MiniGame.Minigame3: return data.winsMinigame3;
            default: return 0;
        }
    }

    public void AddWin(MiniGame game)
    {
        switch (game)
        {
            case MiniGame.Parkour: data.winsParkour++; break;
            case MiniGame.Laser: data.winsLaser++; break;
            case MiniGame.Minigame3: data.winsMinigame3++; break;
        }

        Save();
        OnWinsChanged?.Invoke(game, GetWins(game));
    }

    /// <summary>Devuelve una copia de todos los datos (para pantallas de estadísticas).</summary>
    public PlayerData GetDataCopy()
    {
        return JsonUtility.FromJson<PlayerData>(JsonUtility.ToJson(data));
    }

    #endregion
}