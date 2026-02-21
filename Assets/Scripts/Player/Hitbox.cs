using UnityEngine;

public enum HitboxType { Head, Torso, Arm, Leg }

public class Hitbox : MonoBehaviour
{
    [Tooltip("What part of the body is this collider attached to?")]
    public HitboxType bodyPart;
    
    [Tooltip("Reference to the root HealthManager of this character.")]
    public HealthManager healthManager;

    // This is called by the Raycast in your TacticalFirearm script (server-side only)
    public void TakeDamage(float baseDamage, TacticalFirearm.HitboxDamage damageProfile)
    {
        if (healthManager == null || healthManager.isDead.Value) return;

        float finalDamage = baseDamage;

        // Apply the weapon's specific multipliers for this body part
        switch (bodyPart)
        {
            case HitboxType.Head: 
                finalDamage *= damageProfile.headMult; 
                break;
            case HitboxType.Torso: 
                finalDamage *= damageProfile.torsoMult; 
                break;
            case HitboxType.Arm: 
                finalDamage *= damageProfile.armMult; 
                break;
            case HitboxType.Leg: 
                finalDamage *= damageProfile.legMult; 
                break;
        }

        // Send the final calculated damage to the central health pool
        // Convert the enum to string since ApplyDamage expects a string parameter
        healthManager.ApplyDamage(finalDamage, bodyPart.ToString());
    }
}