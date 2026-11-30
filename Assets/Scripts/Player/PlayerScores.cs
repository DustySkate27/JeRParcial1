using Photon.Pun;
using Photon.Realtime;
using Hashtable = ExitGames.Client.Photon.Hashtable;

public static class PlayerScores
{
    public const string Key = "points";

    // Puntos acumulados de cualquier jugador (0 si todavía no tiene)
    public static int Get(Player p)
    {
        return p != null && p.CustomProperties.TryGetValue(Key, out object v) && v is int i ? i : 0;
    }

    // Cada cliente solo escribe en su propio jugador, así que no hay conflictos entre clientes
    public static void AddToLocal(int amount)
    {
        Player lp = PhotonNetwork.LocalPlayer;
        lp.SetCustomProperties(new Hashtable { { Key, Get(lp) + amount } });
    }

    // Borra los puntos del jugador local (null elimina la clave)
    public static void ResetLocal()
    {
        PhotonNetwork.LocalPlayer.SetCustomProperties(new Hashtable { { Key, null } });
    }
}