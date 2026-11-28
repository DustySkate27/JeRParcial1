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

    protected void Send(RpcTarget target, string id, params object[] args)
        => gm.SendModeMessage(target, id, args);
}