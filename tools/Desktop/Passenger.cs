using UnityEngine;

// The original UpDown only carries player one horizontally.
internal sealed class Passenger : MonoBehaviour
{
    UpDown platform;
    float lastX;

    void OnCollisionStay(Collision hit)
    {
        var next = hit.gameObject.GetComponent<UpDown>();
        if (next == null || next == platform) return;
        foreach (var contact in hit.contacts)
        {
            if (contact.normal.y <= 0) continue;
            platform = next;
            lastX = platform.transform.localPosition.x;
            break;
        }
    }

    void OnCollisionExit(Collision hit)
    {
        if (platform != null && hit.gameObject == platform.gameObject) platform = null;
    }

    void LateUpdate()
    {
        if (platform == null) return;
        float x = platform.transform.localPosition.x;
        transform.localPosition += new Vector3(x - lastX, 0, 0);
        lastX = x;
    }
}
