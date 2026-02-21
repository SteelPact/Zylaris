using UnityEngine;
using FishNet.Object;

public class Player : NetworkBehaviour
{
    // Base class for the player prefab root.
    // The NetworkObject component should be on this same GameObject.
    // All player NetworkBehaviours (PlayerMovement, PlayerCamera, etc.)
    // inherit their ownership from this object's NetworkObject.

    public override void OnStartClient()
    {
        base.OnStartClient();

        if (base.IsOwner)
        {
            Debug.Log($"[CLIENT] Local player spawned. Owner ID: {base.OwnerId}");
        }
    }
}
