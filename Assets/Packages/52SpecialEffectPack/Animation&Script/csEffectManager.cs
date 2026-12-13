using UnityEngine;

public class csEffectManager : MonoBehaviour
{
    public csShowAllEffect effectData;
    public Transform spawnPoint;
    public bool destroyPreviousEffect = true;

    private int currentIndex;
    private GameObject currentEffect;

    void Awake()
    {
        if (effectData == null)
            effectData = GetComponent<csShowAllEffect>();

        if (effectData != null)
            effectData.enabled = false;
    }

    void Start()
    {
        if (effectData == null)
        {
            Debug.LogError("csEffectManager requires a csShowAllEffect component.", this);
            enabled = false;
            return;
        }

        if (effectData.Effect == null || effectData.Effect.Length == 0)
        {
            Debug.LogError("csEffectManager requires at least one assigned effect.", this);
            enabled = false;
            return;
        }

        currentIndex = Mathf.Clamp(effectData.i, 0, effectData.Effect.Length - 1);
        effectData.i = currentIndex;
        SpawnCurrentEffect();
    }

    void Update()
    {
        if (Input.GetKeyDown(KeyCode.Z))
            PreviousEffect();
        else if (Input.GetKeyDown(KeyCode.X))
            NextEffect();
        else if (Input.GetKeyDown(KeyCode.C))
            ReplayCurrentEffect();
    }

    public void PreviousEffect()
    {
        SelectEffect(currentIndex - 1);
    }

    public void NextEffect()
    {
        SelectEffect(currentIndex + 1);
    }

    public void ReplayCurrentEffect()
    {
        SpawnCurrentEffect();
    }

    public void SelectEffect(int index)
    {
        if (effectData == null || effectData.Effect == null || effectData.Effect.Length == 0)
            return;

        currentIndex = (index % effectData.Effect.Length + effectData.Effect.Length) % effectData.Effect.Length;
        effectData.i = currentIndex;
        SpawnCurrentEffect();
    }

    public void SpawnCurrentEffect()
    {
        if (effectData == null || effectData.Effect == null
            || currentIndex < 0 || currentIndex >= effectData.Effect.Length)
        {
            Debug.LogError("csEffectManager cannot spawn an effect with the current configuration.", this);
            return;
        }

        Transform prefab = effectData.Effect[currentIndex];
        if (prefab == null)
        {
            Debug.LogError("Effect at index " + currentIndex + " is not assigned.", this);
            return;
        }

        if (destroyPreviousEffect && currentEffect != null)
            Destroy(currentEffect);

        Vector3 position = spawnPoint != null ? spawnPoint.position : Vector3.zero;
        Quaternion rotation = spawnPoint != null ? spawnPoint.rotation : Quaternion.identity;
        currentEffect = Instantiate(prefab, position, rotation).gameObject;

        if (effectData.Text1 != null)
        {
            string effectName = effectData.EffectName != null
                && currentIndex < effectData.EffectName.Length
                && !string.IsNullOrEmpty(effectData.EffectName[currentIndex])
                ? effectData.EffectName[currentIndex]
                : prefab.name;
            effectData.Text1.text = (currentIndex + 1) + ":" + effectName;
        }
    }
}
