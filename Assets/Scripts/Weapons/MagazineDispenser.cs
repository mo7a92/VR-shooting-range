using System;
using System.Collections;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace VRRange.Weapons
{
    /// <summary>
    /// Magazine pouch / ammo tray (0.5.0). Gripping it with a free hand puts a full magazine for the weapon in the OTHER hand
    /// (or, with no weapon held, the last weapon picked up) straight into the gripping hand. Unlimited supply: it is a range.
    /// The belt pouches follow the player's hips (<see cref="BeltFollower"/>); the booth trays stand on the shooting benches.
    /// </summary>
    [RequireComponent(typeof(XRSimpleInteractable))]
    public class MagazineDispenser : MonoBehaviour
    {
        [Tooltip("Optional: always dispense for this weapon id. Empty = the weapon held in the other hand / the last one held.")]
        [SerializeField] string m_FixedWeaponId;

        XRSimpleInteractable m_Simple;

        /// <summary>Raised after a magazine was put into a hand.</summary>
        public static event Action<MagazineDispenser, Magazine> Dispensed;
        public XRSimpleInteractable Interactable => m_Simple != null ? m_Simple : (m_Simple = GetComponent<XRSimpleInteractable>());

        void Awake() { m_Simple = GetComponent<XRSimpleInteractable>(); }
        void OnEnable() { Interactable.selectEntered.AddListener(OnSelected); }
        void OnDisable() { if (m_Simple != null) m_Simple.selectEntered.RemoveListener(OnSelected); }

        void OnSelected(SelectEnterEventArgs args)
        {
            if (!isActiveAndEnabled) return;
            StartCoroutine(HandOver(args.interactorObject));
        }

        IEnumerator HandOver(IXRSelectInteractor interactor)
        {
            yield return null; // never swap selections inside XRI's own select event
            var mgr = Interactable.interactionManager;
            if (mgr != null && Interactable.isSelected && Interactable.interactorsSelecting.Contains(interactor)) mgr.SelectExit(interactor, (IXRSelectInteractable)Interactable);
            if (!(interactor is XRBaseInputInteractor hand) || mgr == null) yield break;
            if (hand.hasSelection) yield break; // the hand is already holding something
            var weapon = WeaponFor(hand);
            if (weapon == null || weapon.MagazinePrefab == null) { hand.SendHapticImpulse(0.1f, 0.03f); yield break; }
            var attach = hand.GetAttachTransform(null) != null ? hand.GetAttachTransform(null) : hand.transform;
            var mag = weapon.SpawnMagazine(attach.position, attach.rotation, weapon.MagazineSize);
            mgr.SelectEnter((IXRSelectInteractor)hand, (IXRSelectInteractable)mag.Grab);
            hand.SendHapticImpulse(0.3f, 0.04f);
            Dispensed?.Invoke(this, mag);
        }

        /// <summary>The weapon a magazine is wanted for: a fixed id, else the weapon in another hand, else the last weapon held.</summary>
        public Weapon WeaponFor(IXRInteractor hand)
        {
            var all = FindObjectsByType<Weapon>(FindObjectsSortMode.None);
            if (!string.IsNullOrEmpty(m_FixedWeaponId))
                foreach (var w in all) if (w.Definition != null && w.Definition.weaponId == m_FixedWeaponId) return w;
            foreach (var w in all) if (w.IsHeld && !w.IsHeldBy(hand)) return w;
            return Weapon.LastHeld;
        }
    }
}
