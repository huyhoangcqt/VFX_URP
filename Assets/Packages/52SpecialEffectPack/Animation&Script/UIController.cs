using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

public class UIController : MonoBehaviour
{
    public Button buttonPrev;
    public Button buttonReplay;
    public Button buttonNext;
    public csEffectManager effectManager;

    void OnEnable()
    {
        if (effectManager == null)
            effectManager = FindObjectOfType<csEffectManager>();

        if (effectManager == null)
        {
            Debug.LogError("UIController requires a csEffectManager in the scene.", this);
            enabled = false;
            return;
        }

        AddListener(buttonPrev, OnPreviousClicked, "buttonPrev");
        AddListener(buttonReplay, OnReplayClicked, "buttonReplay");
        AddListener(buttonNext, OnNextClicked, "buttonNext");
    }

    void OnDisable()
    {
        RemoveListener(buttonPrev, OnPreviousClicked);
        RemoveListener(buttonReplay, OnReplayClicked);
        RemoveListener(buttonNext, OnNextClicked);
    }

    void AddListener(Button button, UnityEngine.Events.UnityAction listener, string fieldName)
    {
        if (button == null)
        {
            Debug.LogError("UIController is missing " + fieldName + ".", this);
            return;
        }

        button.onClick.AddListener(listener);
    }

    void RemoveListener(Button button, UnityEngine.Events.UnityAction listener)
    {
        if (button != null)
            button.onClick.RemoveListener(listener);
    }

    void OnPreviousClicked()
    {
        effectManager.PreviousEffect();
    }

    void OnReplayClicked()
    {
        effectManager.ReplayCurrentEffect();
    }

    void OnNextClicked()
    {
        effectManager.NextEffect();
    }
}
