using Photon.Pun;
using Photon.Realtime;

public abstract class MiniGameMode
{
    protected readonly GameManager gm;
    protected MiniGameMode(GameManager gm) { this.gm = gm; }

    public abstract void Begin();
    public virtual void Tick() { }
    public virtual void OnMessage(string id, object[] args, PhotonMessageInfo info) { }
    public virtual void OnPlayerLeft(Player player) { }

    // Reconexión: el Master arma el estado actual del modo y se lo manda a quien vuelve
    public virtual object[] GetSyncState() => null;          // null = nada que sincronizar
    public virtual void ApplySyncState(object[] state) { }

    protected void Send(RpcTarget target, string id, params object[] args)
        => gm.SendModeMessage(target, id, args);
}