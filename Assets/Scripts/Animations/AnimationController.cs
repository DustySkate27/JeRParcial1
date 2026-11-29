
using System;
using System.Collections.Generic;
using UnityEngine;

public class AnimationController : MonoBehaviour
{
    [SerializeField] private Animator animator;

    private readonly Dictionary<int, List<Action>> exitCallbacks = new();
    private readonly HashSet<int> activeStates = new();
    private readonly HashSet<int> currentStates = new();

    public Animator Animator => animator;
    [SerializeField] private AnimationData animationData;

    public void Play(string animationName)
    {
        int hash = animationData.GetHash(animationName);
        int layer = animationData.GetLayer(animationName);

        animator.Play(hash, layer);
    }

    public void CrossFade(string animationName, float duration = 0.15f)
    {
        int hash = animationData.GetHash(animationName);
        int layer = animationData.GetLayer(animationName);

        animator.CrossFade(hash, duration, layer);
    }

    private void Awake()
    {
        if (animator == null)
            animator = GetComponent<Animator>();
    }

    private void Update()
    {
        currentStates.Clear();

        for (int i = 0; i < animator.layerCount; i++)
        {
            AnimatorStateInfo current = animator.GetCurrentAnimatorStateInfo(i);

            currentStates.Add(current.fullPathHash);

            if (animator.IsInTransition(i))
            {
                AnimatorStateInfo next = animator.GetNextAnimatorStateInfo(i);
                currentStates.Add(next.fullPathHash);
            }
        }

        foreach (int state in activeStates)
        {
            if (!currentStates.Contains(state))
                InvokeExit(state);
        }

        activeStates.Clear();

        foreach (int state in currentStates)
            activeStates.Add(state);
        
    }

    // PLAY

    public void Play(int stateHash, int layer = 0, float normalizedTime = 0f)
    {
        animator.Play(stateHash, layer, normalizedTime);
    }

    // CROSSFADE

    public void CrossFade(
        int stateHash,
        float duration = 0.15f,
        int layer = 0,
        float normalizedTime = 0f)
    {
        animator.CrossFade(stateHash, duration, layer, normalizedTime);
    }

    // PARAMETERS

    public void SetFloat(int hash, float value)
    {
        animator.SetFloat(hash, value);
    }

    public void SetBool(int hash, bool value)
    {
        animator.SetBool(hash, value);
    }

    public void SetInteger(int hash, int value)
    {
        animator.SetInteger(hash, value);
    }

    public void SetTrigger(int hash)
    {
        animator.SetTrigger(hash);
    }

    public void ResetTrigger(int hash)
    {
        animator.ResetTrigger(hash);
    }

    // STATE CHECKS

    public bool IsPlaying(int stateHash, int layer = 0)
    {
        AnimatorStateInfo state = animator.GetCurrentAnimatorStateInfo(layer);

        return state.fullPathHash == stateHash;
    }

    public bool IsInTransition(int layer = 0)
    {
        return animator.IsInTransition(layer);
    }

    public float GetNormalizedTime(int layer = 0)
    {
        return animator.GetCurrentAnimatorStateInfo(layer).normalizedTime;
    }

    // EXIT CALLBACKS

    public void OnExit(int stateHash, Action callback)
    {
        if (!exitCallbacks.TryGetValue(stateHash, out var callbacks))
        {
            callbacks = new List<Action>();
            exitCallbacks.Add(stateHash, callbacks);
        }

        callbacks.Add(callback);
    }

    public void OnExit(string animationName, Action callback)
    {
        OnExit(animationData.GetHash(animationName), callback);
    }

    public void OnExitOnce(string animationName, Action callback)
    {
        int stateHash = animationData.GetHash(animationName);
        Action oneShotCallback = null;
        oneShotCallback = () =>
        {
            RemoveExitCallback(stateHash, oneShotCallback);
            callback?.Invoke();
        };

        OnExit(stateHash, oneShotCallback);
    }

    public void RemoveExitCallback(int stateHash, Action callback)
    {
        if (exitCallbacks.TryGetValue(stateHash, out var callbacks))
            callbacks.Remove(callback);
    }

    private void InvokeExit(int stateHash)
    {
        if (!exitCallbacks.TryGetValue(stateHash, out var callbacks))
            return;

        foreach (Action callback in callbacks.ToArray())
            callback?.Invoke();
    }
}
