using UnityEngine;

namespace RubberbandRacing.Band
{
    /// <summary>
    /// Test driver for bands the local player doesn't control: throws with random aim/power/spin and
    /// makes a few random tugs. Offline it stands in for other players; online the host can add bot bands.
    /// </summary>
    [RequireComponent(typeof(BandController))]
    public class BandBot : MonoBehaviour
    {
        public Vector2 thinkTime = new Vector2(0.6f, 2.5f);
        public Vector2 tugDistance = new Vector2(0.01f, 0.04f);
        public float tugDuration = 0.6f;

        BandController _band;
        float _wait;
        Vector3 _tugStart, _tugEnd;
        float _tugT;

        /// <summary>Drive the band even though it is the local player's (dev autoplay for multi-instance tests).</summary>
        public bool autoplay;

        bool IsControlledByPlayer => !autoplay && BandToyManager.Instance && BandToyManager.Instance.LocalBand == _band;

        void Awake()
        {
            _band = GetComponent<BandController>();
            _band.StateChanged += _ => _wait = Random.Range(thinkTime.x, thinkTime.y);
        }

        void Update()
        {
            if (IsControlledByPlayer || _band.IsRemote) return;
            if (BandToyManager.Instance && !BandToyManager.Instance.BotsEnabled) return;
            _wait -= Time.deltaTime;

            switch (_band.State)
            {
                case BandState.InHand when _wait <= 0f:
                    var thrower = FindAnyObjectByType<BandThrowController>();
                    if (thrower == null) return;
                    float power = Random.Range(0.35f, 0.8f);
                    float yaw = Random.Range(-18f, 18f);
                    float spin = Random.Range(-20f, 20f);
                    _band.Throw(thrower.MakeLaunch(power, yaw, spin, Random.Range(int.MinValue, int.MaxValue)));
                    break;

                case BandState.Ready when _wait <= 0f:
                    StartTug();
                    break;

                case BandState.Pinching:
                    _tugT += Time.deltaTime / tugDuration;
                    _band.UpdatePinch(Vector3.Lerp(_tugStart, _tugEnd, Mathf.SmoothStep(0f, 1f, _tugT)));
                    if (_tugT >= 1.15f) _band.EndPinch();
                    break;
            }
        }

        void StartTug()
        {
            var sim = _band.Sim;
            int node = Random.Range(0, sim.NodeCount);
            Vector3 p = sim.Positions[node];
            Vector3 tangent = sim.Positions[sim.Wrap(node + 1)] - sim.Positions[sim.Wrap(node - 1)];
            Vector3 normal = Vector3.Cross(Vector3.up, tangent).normalized;
            if (Random.value < 0.5f) normal = -normal;
            Vector3 dir = (normal + tangent.normalized * Random.Range(-0.5f, 0.5f)).normalized;
            _tugStart = new Vector3(p.x, 0f, p.z);
            _tugEnd = _tugStart + dir * Random.Range(tugDistance.x, tugDistance.y);
            _tugT = 0f;
            _band.TryBeginPinch(_tugStart, 0.002f);
        }
    }
}
