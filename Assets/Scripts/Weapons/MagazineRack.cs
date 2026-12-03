using System;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;

namespace VRRange.Weapons
{
    /// <summary>
    /// 0.5.1 booth ammo tray: one real, grabbable magazine per weapon (pistol, rifle, SMG, AKM magazines and the sniper's
    /// stripper clip) lies in its slot. Grab it like any object; a fresh one appears in the slot a moment later (it is a
    /// range: the supply never runs out). Racked magazines hold still and never tidy themselves away.
    /// </summary>
    public class MagazineRack : MonoBehaviour
    {
        [Serializable]
        public class Slot
        {
            public string label;
            public Magazine prefab;
            public Transform pose;
            [NonSerialized] public Magazine current;
            [NonSerialized] public float refillAt = -1f;
        }

        [SerializeField] Slot[] m_Slots = new Slot[0];
        [SerializeField, Range(0.2f, 5f)] float m_RefillSeconds = 1f;

        public Slot[] Slots => m_Slots;
        public float RefillSeconds => m_RefillSeconds;

        public void Configure(Slot[] slots) { m_Slots = slots; }

        void Start() { foreach (var s in m_Slots) Spawn(s); }

        void OnDestroy()
        {
            foreach (var s in m_Slots) if (s != null && s.current != null && s.current.IsRacked) Destroy(s.current.gameObject);
        }

        void Spawn(Slot s)
        {
            if (s == null || s.prefab == null || s.pose == null) return;
            var m = Instantiate(s.prefab, s.pose.position, s.pose.rotation);
            m.name = s.prefab.name;
            m.SetRounds(m.Capacity);
            m.SetRacked(true);
            s.current = m; s.refillAt = -1f;
            m.Grab.selectEntered.AddListener(args => OnTaken(s, m, args));
        }

        void OnTaken(Slot s, Magazine m, SelectEnterEventArgs args)
        {
            m.SetRacked(false);
            if (s.current == m) { s.current = null; s.refillAt = Time.time + m_RefillSeconds; }
        }

        void Update()
        {
            foreach (var s in m_Slots)
            {
                if (s == null) continue;
                if (s.current == null && s.refillAt < 0f) s.refillAt = Time.time + m_RefillSeconds; // destroyed some other way
                if (s.current == null && Time.time >= s.refillAt) Spawn(s);
            }
        }
    }
}
