using RubberbandRacing.Core;
using RubberbandRacing.UI;
using UnityEngine;

namespace RubberbandRacing.Band
{
    /// <summary>
    /// Pinch-and-pull tugs on the local band: press on the band to pinch the nearest point, drag to pull it,
    /// release to let it spring back. The hand closes on the held node and opens on release.
    /// With a gamepad the left stick moves the hand and A (or RT) pinches.
    /// </summary>
    public class BandTugController : MonoBehaviour
    {
        public Camera cam;
        public Material fingerMaterial;
        public Color fingerColor = new Color(0.96f, 0.80f, 0.68f);
        [Tooltip("Pick radius in screen pixels.")]
        public float pickPixels = 28f;
        [Tooltip("Pick radius with a gamepad's cursor (screen pixels): it's harder to aim than a mouse.")]
        public float padPickPixels = 48f;
        [Tooltip("Smallest pick radius in metres.")]
        public float minPickRadius = 0.006f;

        Transform _fingerA, _fingerB;
        float _closed; // 0 open … 1 closed
        bool _ownsPinch;
        BandToyManager Manager => BandToyManager.Instance;

        void Awake()
        {
            if (!cam) cam = Camera.main;
            _fingerA = MakeFinger("FingerA");
            _fingerB = MakeFinger("FingerB");
            ShowFingers(false);
        }

        Transform MakeFinger(string n)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            go.name = n;
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(transform, false);
            go.transform.localScale = new Vector3(0.009f, 0.007f, 0.011f);
            var mr = go.GetComponent<MeshRenderer>();
            if (fingerMaterial) mr.sharedMaterial = fingerMaterial;
            var mpb = new MaterialPropertyBlock();
            mpb.SetColor("_BaseColor", fingerColor);
            mr.SetPropertyBlock(mpb);
            return go.transform;
        }

        void ShowFingers(bool v)
        {
            _fingerA.gameObject.SetActive(v);
            _fingerB.gameObject.SetActive(v);
        }

        void Update()
        {
            var band = Manager ? Manager.LocalBand : null;
            if (band == null || cam == null) return;

            if (!Manager.LocalInputEnabled && band.State == BandState.Pinching) band.EndPinch();
            bool active = Manager.LocalInputEnabled && (band.CanTug || band.State == BandState.Pinching || band.State == BandState.Recovering);
            Vector2 screen = GameInput.PointerPosition;
            if (!active || !PlayArea.RaycastFloor(cam.ScreenPointToRay(screen), out Vector3 point))
            {
                ShowFingers(false);
                Cursor.visible = true;
                return;
            }

            float pickRadius = Mathf.Max(minPickRadius, WorldPerPixel(point) * (GameInput.UsingPad ? padPickPixels : pickPixels));
            bool hover = band.CanTug && band.Sim.FindNearestNode(point, pickRadius) >= 0;

            if (band.CanTug && GameInput.PointerPressed && !BandToyUI.IsPointerOverUI(screen))
                _ownsPinch = band.TryBeginPinch(point, pickRadius);

            // Only drive pinches this controller started (bots/tests may pinch too).
            if (_ownsPinch && band.State == BandState.Pinching)
            {
                band.UpdatePinch(point);
                if (!GameInput.PointerHeld) band.EndPinch();
            }
            if (band.State != BandState.Pinching) _ownsPinch = false;
            bool pinching = band.State == BandState.Pinching && band.Sim.IsPinched;

            _closed = Mathf.MoveTowards(_closed, pinching ? 1f : 0f, Time.deltaTime * 10f);
            var hand = Floor.HandCursor.Instance;
            if (hand)
            {
                ShowFingers(false);
                hand.Pinch(point, Vector3.ProjectOnPlane(cam.transform.forward, Vector3.up), 1f - _closed,
                    pinching ? band.Sim : null);
                return;
            }
            // Legacy fallback for scenes without the bedroom cursor.
            Vector3 at = pinching ? band.Sim.Positions[band.Sim.PinchedNode] : point;
            float gap = Mathf.Lerp(0.016f, 0.004f, _closed);
            float lift = pinching ? 0.004f : (hover ? 0.012f : 0.02f);
            Vector3 side = Vector3.Cross(Vector3.up, (at - cam.transform.position).normalized).normalized;
            _fingerA.position = at + Vector3.up * lift + side * gap;
            _fingerB.position = at + Vector3.up * lift - side * gap;
            _fingerA.rotation = _fingerB.rotation = Quaternion.LookRotation(Vector3.ProjectOnPlane(cam.transform.forward, Vector3.up), Vector3.up);
            ShowFingers(true);
            Cursor.visible = !(pinching || hover);
        }

        float WorldPerPixel(Vector3 at)
        {
            float dist = Vector3.Distance(cam.transform.position, at);
            return 2f * dist * Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad) / Screen.height;
        }

        void OnDisable() => Cursor.visible = true;
    }
}
