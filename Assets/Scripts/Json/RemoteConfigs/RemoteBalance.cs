using System.Threading.Tasks;
using Photon.Pun;
using Unity.Services.Authentication;
using Unity.Services.Core;
using Unity.Services.RemoteConfig;
using UnityEngine;

public static class RemoteBalance
{
    public const string ConfigKey = "balance";   // clave en Remote Config
    public const string RoomKey = "balance";     // clave en las propiedades de la sala

    private struct UserAttributes { }
    private struct AppAttributes { }

    // JSON descargado por este cliente (vacío si falló o no hay internet)
    public static string LocalJson { get; private set; } = "";

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static async void Bootstrap()
    {
        await Fetch();
    }

    public static async Task Fetch()
    {
        try
        {
            if (UnityServices.State != ServicesInitializationState.Initialized)
                await UnityServices.InitializeAsync();

            if (!AuthenticationService.Instance.IsSignedIn)
                await AuthenticationService.Instance.SignInAnonymouslyAsync();

            var tcs = new TaskCompletionSource<bool>();
            void OnFetched(ConfigResponse r) { tcs.TrySetResult(true); }

            RemoteConfigService.Instance.FetchCompleted += OnFetched;
            RemoteConfigService.Instance.FetchConfigs(new UserAttributes(), new AppAttributes());

            // Si tarda más de 5 s, seguimos con los valores locales
            await Task.WhenAny(tcs.Task, Task.Delay(5000));
            RemoteConfigService.Instance.FetchCompleted -= OnFetched;

            LocalJson = RemoteConfigService.Instance.appConfig.GetJson(ConfigKey, "");
            Debug.Log($"[RemoteBalance] json='{LocalJson}'");
        }
        catch (System.Exception e)
        {
            Debug.LogWarning($"[RemoteBalance] sin config remota, se usan valores locales. {e.Message}");
        }
    }

    // JSON que debe usarse ahora: el que publicó el Master en la sala, o el propio
    public static string Current()
    {
        if (PhotonNetwork.InRoom &&
            PhotonNetwork.CurrentRoom.CustomProperties.TryGetValue(RoomKey, out object v) &&
            v is string s && !string.IsNullOrEmpty(s))
            return s;

        return LocalJson;
    }

    // Pisa solo los campos presentes en el JSON; el resto queda como lo cargó el caller
    public static void Overwrite(BalanceConfig target)
    {
        string json = Current();
        if (string.IsNullOrEmpty(json)) return;

        try { JsonUtility.FromJsonOverwrite(json, target); }
        catch (System.Exception e) { Debug.LogWarning($"[RemoteBalance] JSON inválido: {e.Message}"); }
    }
}