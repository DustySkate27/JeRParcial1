
using System;
using System.Collections.Generic;
using UnityEngine;

[CreateAssetMenu(menuName = "Animation/Animation Data")]
public class AnimationData : ScriptableObject
{
    [Serializable]
    public class AnimationEntry
    {
        public string name;
        public string stateName;
        public int layer;
        
        [HideInInspector]
        public int hash;
    }

    [SerializeField] private List<AnimationEntry> animations = new();

    public int GetHash(string animationName)
    {
        AnimationEntry entry = animations.Find(
            x => x.name == animationName
        );

        if (entry == null)
        {
            Debug.LogWarning($"Animation '{animationName}' not found.");
            return 0;
        }

        return entry.hash;
    }

    public int GetLayer(string animationName)
    {
        AnimationEntry entry = animations.Find(
            x => x.name == animationName
        );

        return entry != null ? entry.layer : 0;
    }

    private void OnValidate()
    {
        foreach (AnimationEntry entry in animations)
        {
            if (string.IsNullOrEmpty(entry.stateName))
                continue;

            entry.hash = Animator.StringToHash(entry.stateName);
        }
    }
}
