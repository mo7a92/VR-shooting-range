using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Filtering;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace VRRange.Weapons
{
    /// <summary>
    /// A weapon-wall hook (0.5.0) takes only its own weapon: no magazine, casing or other gun snaps onto it. Registered on the
    /// socket interactor at runtime as a hover and select filter.
    /// </summary>
    [RequireComponent(typeof(XRSocketInteractor))]
    public class WeaponSocketFilter : MonoBehaviour, IXRSelectFilter, IXRHoverFilter
    {
        [SerializeField] string m_WeaponId;
        XRSocketInteractor m_Socket;

        public string WeaponId { get => m_WeaponId; set => m_WeaponId = value; }
        public bool canProcess => isActiveAndEnabled;

        void Awake() { m_Socket = GetComponent<XRSocketInteractor>(); }
        void OnEnable() { if (m_Socket == null) m_Socket = GetComponent<XRSocketInteractor>(); m_Socket.selectFilters.Add(this); m_Socket.hoverFilters.Add(this); }
        void OnDisable() { if (m_Socket == null) return; m_Socket.selectFilters.Remove(this); m_Socket.hoverFilters.Remove(this); }

        bool Accepts(IXRInteractable interactable)
        {
            var w = interactable?.transform != null ? interactable.transform.GetComponent<Weapon>() : null;
            return w != null && (string.IsNullOrEmpty(m_WeaponId) || (w.Definition != null && w.Definition.weaponId == m_WeaponId));
        }

        public bool Process(IXRSelectInteractor interactor, IXRSelectInteractable interactable) => Accepts(interactable);
        public bool Process(IXRHoverInteractor interactor, IXRHoverInteractable interactable) => Accepts(interactable);
    }
}
