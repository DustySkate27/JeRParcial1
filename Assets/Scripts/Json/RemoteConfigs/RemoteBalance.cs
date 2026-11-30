using System.Threading.Tasks;
using Photon.Pun;
using Unity.Services.Authentication;
using Unity.Services.Core;
using Unity.Services.Core.Environments;
using Unity.Services.RemoteConfig;
using UnityEngine;

public static class RemoteBalance
{
    public const string ConfigKey = "balance";   // clave en Remote Config
    public const string RoomKey = "balance";     // clave en las propiedades de la sala

    // En el editor y en builds de desarrollo usa "development", si no "production"

    private struct UserAttributes { }
    private struct AppAttributes { }

    // JSON descargado por este cliente (vacío si falló o no hay internet)
    public static string LocalJson { get; private set; } = "";

    // Nombre exacto del environment en el dashboard (minúsculas, sin espacios)
    private const string DevEnvironment = "parcial2";
    private static string EnvironmentName =>
        (Application.isEditor || Debug.isDebugBuild) ? DevEnvironment : "production";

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
            {
                var options = new InitializationOptions().SetEnvironmentName(EnvironmentName);
                await UnityServices.InitializeAsync(options);
            }

            if (!AuthenticationService.Instance.IsSignedIn)
                await AuthenticationService.Instance.SignInAnonymouslyAsync();

            var tcs = new TaskCompletionSource<ConfigResponse>();
            void OnFetched(ConfigResponse r) { tcs.TrySetResult(r); }

            RemoteConfigService.Instance.FetchCompleted += OnFetched;
            RemoteConfigService.Instance.FetchConfigs(new UserAttributes(), new AppAttributes());

            Task done = await Task.WhenAny(tcs.Task, Task.Delay(5000));
            RemoteConfigService.Instance.FetchCompleted -= OnFetched;

            if (done != tcs.Task)
            {
                Debug.LogWarning("[RemoteBalance] TIMEOUT: el fetch no respondió en 5 s");
            }
            else
            {
                var r = tcs.Task.Result;
                Debug.Log($"[RemoteBalance] env='{EnvironmentName}', status={r.status}, origen={r.requestOrigin}");
            }

            var keys = RemoteConfigService.Instance.appConfig.GetKeys();
            Debug.Log($"[RemoteBalance] claves recibidas ({keys.Length}): {string.Join(", ", keys)}");

            // GetJson, y si viene vacío, GetString (por si la clave se creó como String)
            string json = RemoteConfigService.Instance.appConfig.GetJson(ConfigKey, "");
            if (string.IsNullOrEmpty(json))
                json = RemoteConfigService.Instance.appConfig.GetString(ConfigKey, "");

            LocalJson = json;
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