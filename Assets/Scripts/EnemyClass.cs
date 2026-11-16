using UnityEngine;

public enum EnemyClass
{
    Sniper,
    Rifleman,
    Shotgunner,
}

/// <summary>
/// Per-class weapon tuning and color coding for enemies.
/// </summary>
public readonly struct EnemyClassStats
{
    public readonly float Range;          // max distance at which the enemy engages
    public readonly float Damage;         // damage per pellet
    public readonly int Pellets;          // rays per shot (shotgun > 1)
    public readonly float SpreadDegrees;  // cone half-angle for inaccuracy
    public readonly float Cooldown;       // seconds between shots
    public readonly float AimTime;        // delay after spotting the player before the first shot
    public readonly Color Color;

    public EnemyClassStats(float range, float damage, int pellets, float spread,
                           float cooldown, float aimTime, Color color)
    {
        Range = range;
        Damage = damage;
        Pellets = pellets;
        SpreadDegrees = spread;
        Cooldown = cooldown;
        AimTime = aimTime;
        Color = color;
    }

    // Sniper: long range, slow, hard-hitting and accurate. Blue.
    public static readonly EnemyClassStats Sniper =
        new EnemyClassStats(35f, 35f, 1, 0.5f, 2.5f, 1.0f, new Color(0.15f, 0.4f, 1f));

    // Rifleman: medium range, steady fire, moderate spread. Green.
    public static readonly EnemyClassStats Rifleman =
        new EnemyClassStats(18f, 7f, 1, 2.5f, 0.35f, 0.5f, new Color(0.2f, 0.8f, 0.25f));

    // Shotgunner: short range, a burst of pellets with a wide cone. Orange.
    public static readonly EnemyClassStats Shotgunner =
        new EnemyClassStats(8f, 5f, 8, 7f, 1.2f, 0.3f, new Color(1f, 0.5f, 0.1f));

    public static EnemyClassStats For(EnemyClass enemyClass) => enemyClass switch
    {
        EnemyClass.Sniper => Sniper,
        EnemyClass.Rifleman => Rifleman,
        EnemyClass.Shotgunner => Shotgunner,
        _ => Rifleman,
    };
}
