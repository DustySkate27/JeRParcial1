using System;

[Serializable]
public class BalanceConfig
{
    // ---- Jugador ----
    public float playerSpeed;
    public float playerJump;
    public float playerAttackCD;

    // ---- Parkour ----
    public int parkourCountdown;
    public int[] parkourPoints;
    public float parkourReturnDelay;

    // ---- Láser ----
    public float laserDuration;
    public int laserCountdown;
    public float laserReturnDelay;
    public int[] laserPoints;
    public float laserRange;
    public float laserTieWindow;
    public int laserPrivatePoints;
    public int laserPrivateMax;
    public float laserPrivateRespawn;
    public int laserGenericPoints;
    public float laserGenericRespawn;
    public int laserExclusivePoints;
    public float laserExclusiveRespawn;

    // ---- Dodgeball ----
    public float dodgeballDuration;
    public int dodgeballCountdown;
    public int[] dodgeballPoints;
    public float dodgeballReturnDelay;
    public int dodgeballBallsPerPlayer;
    public float dodgeballBallSpacing;
    public float dodgeballThrowSpeed;
    public float dodgeballGrabDistance;
    public float dodgeballGrabRange;
    public float dodgeballGrabRadius;
    public float dodgeballFallY;

    public void CaptureFrom(GameManager g)
    {
        parkourCountdown = g.parkourCountdown;
        parkourPoints = (int[])g.parkourPoints.Clone();
        parkourReturnDelay = g.parkourReturnDelay;

        laserDuration = g.laserDuration;
        laserCountdown = g.laserCountdown;
        laserReturnDelay = g.laserReturnDelay;
        laserPoints = (int[])g.laserPoints.Clone();
        laserRange = g.laserRange;
        laserTieWindow = g.laserTieWindow;
        laserPrivatePoints = g.laserPrivatePoints;
        laserPrivateMax = g.laserPrivateMax;
        laserPrivateRespawn = g.laserPrivateRespawn;
        laserGenericPoints = g.laserGenericPoints;
        laserGenericRespawn = g.laserGenericRespawn;
        laserExclusivePoints = g.laserExclusivePoints;
        laserExclusiveRespawn = g.laserExclusiveRespawn;

        dodgeballDuration = g.MatchDuration;
        dodgeballCountdown = g.dodgeballCountdown;
        dodgeballPoints = (int[])g.dodgeballPoints.Clone();
        dodgeballReturnDelay = g.dodgeballReturnDelay;
        dodgeballBallsPerPlayer = g.dodgeballBallsPerPlayer;
        dodgeballBallSpacing = g.dodgeballBallSpacing;
        dodgeballThrowSpeed = g.dodgeballThrowSpeed;
        dodgeballGrabDistance = g.dodgeballGrabDistance;
        dodgeballGrabRange = g.dodgeballGrabRange;
        dodgeballGrabRadius = g.dodgeballGrabRadius;
        dodgeballFallY = g.dodgeballFallY;
    }

    public void ApplyTo(GameManager g)
    {
        g.parkourCountdown = parkourCountdown;
        g.parkourPoints = parkourPoints;
        g.parkourReturnDelay = parkourReturnDelay;

        g.laserDuration = laserDuration;
        g.laserCountdown = laserCountdown;
        g.laserReturnDelay = laserReturnDelay;
        g.laserPoints = laserPoints;
        g.laserRange = laserRange;
        g.laserTieWindow = laserTieWindow;
        g.laserPrivatePoints = laserPrivatePoints;
        g.laserPrivateMax = laserPrivateMax;
        g.laserPrivateRespawn = laserPrivateRespawn;
        g.laserGenericPoints = laserGenericPoints;
        g.laserGenericRespawn = laserGenericRespawn;
        g.laserExclusivePoints = laserExclusivePoints;
        g.laserExclusiveRespawn = laserExclusiveRespawn;

        g.MatchDuration = dodgeballDuration;
        g.dodgeballCountdown = dodgeballCountdown;
        g.dodgeballPoints = dodgeballPoints;
        g.dodgeballReturnDelay = dodgeballReturnDelay;
        g.dodgeballBallsPerPlayer = dodgeballBallsPerPlayer;
        g.dodgeballBallSpacing = dodgeballBallSpacing;
        g.dodgeballThrowSpeed = dodgeballThrowSpeed;
        g.dodgeballGrabDistance = dodgeballGrabDistance;
        g.dodgeballGrabRange = dodgeballGrabRange;
        g.dodgeballGrabRadius = dodgeballGrabRadius;
        g.dodgeballFallY = dodgeballFallY;
    }
}