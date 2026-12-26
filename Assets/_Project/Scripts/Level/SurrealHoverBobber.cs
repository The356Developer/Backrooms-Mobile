using UnityEngine;

/// <summary>
/// Lightweight component that slowly bobs and rotates a floating surreal anomaly in mid-air.
/// </summary>
public class SurrealHoverBobber : MonoBehaviour
{
    public float bobSpeed = 0.7f;
    public float bobHeight = 0.25f;
    public float rotationSpeed = 1.5f;

    private Vector3 basePosition;
    private float seed;

    private void Start()
    {
        basePosition = transform.position;
        seed = Random.Range(0f, 100f);
    }

    private void Update()
    {
        float time = Time.time + seed;
        float yOffset = Mathf.Sin(time * bobSpeed) * bobHeight;
        transform.position = basePosition + new Vector3(0f, yOffset, 0f);

        transform.Rotate(Vector3.up, rotationSpeed * Time.deltaTime, Space.World);
    }
}
