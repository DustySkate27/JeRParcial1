using UnityEngine;

public enum LaserTargetKind { Private = 0, Generic = 1, Exclusive = 2 }

public class LaserTarget : MonoBehaviour
{
    public LaserTargetKind Kind { get; private set; }
    public int Id { get; private set; }        // solo dianas compartidas
    public int SlotIndex { get; private set; } // índice en la lista de spawns de su tipo
    public bool Consumed { get; set; }         // evita contar dos veces un mismo impacto local

    public void Setup(LaserTargetKind kind, int id, int slot)
    {
        Kind = kind;
        Id = id;
        SlotIndex = slot;
    }
}
