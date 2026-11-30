using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace Pvz.Runtime
{
    /// <summary>Hidden toy-like secret weapon, unlocked after three completed shifts.</summary>
    [RequireComponent(typeof(XRGrabInteractable), typeof(Rigidbody))]
    public sealed class SecretPistol : MonoBehaviour
    {
        public const string CompletedGamesKey = "pvz.secret.completedGames";

        [SerializeField] private Transform muzzle;
        [SerializeField] private ShiftDirector director;
        [SerializeField] private float range = 8f;

        private XRGrabInteractable grab;
        private Rigidbody body;
        private Renderer[] visuals;
        private Collider hitBox;
        private AudioSource audioSource;
        private static AudioClip shotSound;

        public bool IsUnlocked { get; private set; }
        public int ShotsFired { get; private set; }
        public string LastHit { get; private set; } = string.Empty;

        private void Awake()
        {
            grab = GetComponent<XRGrabInteractable>();
            body = GetComponent<Rigidbody>();
            visuals = GetComponentsInChildren<Renderer>(true);
            hitBox = GetComponent<Collider>();
            audioSource = GetComponent<AudioSource>();
            RefreshUnlock();
        }

        private void OnEnable()
        {
            grab.activated.AddListener(OnActivated);
            grab.selectEntered.AddListener(OnSelected);
            grab.selectExited.AddListener(OnReleased);
            if (director != null) director.ShiftEnded += OnShiftEnded;
        }

        private void OnDisable()
        {
            grab.activated.RemoveListener(OnActivated);
            grab.selectEntered.RemoveListener(OnSelected);
            grab.selectExited.RemoveListener(OnReleased);
            if (director != null) director.ShiftEnded -= OnShiftEnded;
        }

        internal void Configure(Transform muzzleTransform, ShiftDirector shiftDirector)
        {
            muzzle = muzzleTransform;
            if (director != null && isActiveAndEnabled) director.ShiftEnded -= OnShiftEnded;
            director = shiftDirector;
            if (director != null && isActiveAndEnabled) director.ShiftEnded += OnShiftEnded;
        }

        private void OnShiftEnded() => RecordCompletedGame();

        internal void RecordCompletedGame()
        {
            var completed = Mathf.Min(3, PlayerPrefs.GetInt(CompletedGamesKey, 0) + 1);
            PlayerPrefs.SetInt(CompletedGamesKey, completed);
            PlayerPrefs.Save();
            RefreshUnlock();
        }

        private void RefreshUnlock()
        {
            IsUnlocked = PlayerPrefs.GetInt(CompletedGamesKey, 0) >= 3;
            if (visuals != null) foreach (var visual in visuals) visual.enabled = IsUnlocked;
            if (hitBox != null) hitBox.enabled = IsUnlocked;
            if (grab != null) grab.enabled = IsUnlocked;
            if (body != null) body.isKinematic = !IsUnlocked || !grab.isSelected;
        }

        private void OnActivated(ActivateEventArgs _) => Fire();

        private void OnSelected(SelectEnterEventArgs _)
        {
            if (body != null) body.isKinematic = false;
        }

        private void OnReleased(SelectExitEventArgs _)
        {
            if (body != null && IsUnlocked) body.isKinematic = false;
        }

        /// <summary>Same muzzle ray and controller trigger as the handheld scanner.</summary>
        public void Fire()
        {
            if (!IsUnlocked || director == null || !director.IsStarted || director.IsShiftOver) return;
            ShotsFired++;
            if (audioSource != null) audioSource.PlayOneShot(ShotSound());
            var origin = muzzle != null ? muzzle : transform;
            var hits = Physics.RaycastAll(origin.position, origin.forward, range, ~0, QueryTriggerInteraction.Collide);
            System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
            LastHit = "nothing";
            foreach (var hit in hits)
            {
                if (hit.collider.transform.IsChildOf(transform)) continue;
                if (hit.collider.isTrigger && hit.collider.GetComponentInParent<Customer>() == null) continue;
                LastHit = $"{hit.collider.name} @ {hit.distance:0.00} m";
                var customer = hit.collider.GetComponentInParent<Customer>();
                if (customer != null && !customer.IsDead) director.ShootCustomer(customer, hit.point);
                break; // the first solid thing stops the shot
            }
        }

        private static AudioClip ShotSound()
        {
            if (shotSound != null) return shotSound;
            const int samples = 4410, frequency = 22050;
            var data = new float[samples];
            var random = new System.Random(704);
            for (var i = 0; i < samples; i++)
            {
                var decay = Mathf.Exp(-i * 12f / samples);
                data[i] = (float)(random.NextDouble() * 2 - 1) * decay * 0.5f;
            }
            shotSound = AudioClip.Create("Secret pistol shot", samples, 1, frequency, false);
            shotSound.SetData(data, 0);
            return shotSound;
        }
    }
}
