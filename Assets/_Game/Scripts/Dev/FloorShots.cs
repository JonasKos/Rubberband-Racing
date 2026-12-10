using System.Collections;
using System.IO;
using RubberbandRacing.Band;
using RubberbandRacing.CameraControl;
using UnityEngine;

namespace RubberbandRacing.Dev
{
    /// <summary>
    /// Fixed camera shots of the bedroom (plan M6k), for before/after looks: the throw view, the vote overview, the
    /// toys at the rug's edges from low down, a close-up of a band on the rug, and the room from a corner. Call
    /// <see cref="Run"/> in Play mode on the Floor scene (offline is fine); PNGs land in <paramref name="dir"/>.
    /// </summary>
    public class FloorShots : MonoBehaviour
    {
        public static string Run(string dir = "Logs/FloorShots/latest")
        {
            if (!Application.isPlaying) return "ERROR: enter Play mode on the Floor scene first";
            var go = new GameObject("FloorShots");
            go.AddComponent<FloorShots>().StartCoroutine(go.GetComponent<FloorShots>().Shoot(Path.GetFullPath(dir)));
            return Path.GetFullPath(dir);
        }

        IEnumerator Shoot(string dir)
        {
            Directory.CreateDirectory(dir);
            foreach (var f in Directory.GetFiles(dir, "*.png")) File.Delete(f);
            var cam = Camera.main;
            var ctl = cam ? cam.GetComponent<FloorCameraController>() : null;
            var area = PlayArea.Instance;
            if (!cam || !ctl || !area) { Destroy(gameObject); yield break; }

            yield return new WaitForSeconds(0.6f);
            yield return Capture(dir, "1_throw");

            ctl.FrameOverride = new Bounds(area.MatCenter, new Vector3(area.matSize.x, 0.01f, area.matSize.y));
            yield return new WaitForSeconds(1.6f);
            yield return Capture(dir, "2_vote");
            ctl.FrameOverride = null;

            ctl.enabled = false;
            Pose(cam, new Vector3(-0.6f, 0.28f, -1.2f), new Vector3(-1.6f, 0.05f, 0.5f), 40f);
            yield return Settle();
            yield return Capture(dir, "3_toys_left");
            Pose(cam, new Vector3(0.4f, 0.3f, 0.2f), new Vector3(1.7f, 0.08f, 0.1f), 40f);
            yield return Settle();
            yield return Capture(dir, "4_toys_right");
            Pose(cam, new Vector3(-2.5f, 1.7f, -2.6f), new Vector3(0.8f, 0.4f, 1.6f), 55f);
            yield return Settle();
            yield return Capture(dir, "5_room");
            // A band lying on the rug (any that isn't in a hand), close up, then the hand pinching it for a tug.
            BandController band = null;
            foreach (var b in FindObjectsByType<BandController>())
                if (b.State != BandState.InHand && b.State != BandState.InAir && PlayArea.Instance.Contains(new Vector2(b.GetBounds().center.x, b.GetBounds().center.z))) { band = b; break; }
            if (band)
            {
                var c = band.GetBounds().center;
                c.y = 0f;
                Pose(cam, c + new Vector3(0.03f, 0.14f, -0.17f), c, 40f);
                yield return Settle();
                yield return Capture(dir, "6_band_close");
                var hand = Floor.HandCursor.Instance;
                if (hand)
                {
                    Vector3 node = band.Sim.Positions[0];
                    Vector3 fwd = Vector3.ProjectOnPlane(cam.transform.forward, Vector3.up);
                    for (int i = 0; i < 8; i++) { hand.Pinch(node, fwd, 0.6f); yield return null; }
                    hand.Pinch(node, fwd, 0.6f);
                    yield return Capture(dir, "7_pinch_open");
                    for (int i = 0; i < 20; i++) { hand.Pinch(node, fwd, 0f); yield return null; }
                    hand.Pinch(node, fwd, 0f);
                    yield return Capture(dir, "8_pinch_shut");
                }
            }
            ctl.enabled = true;
            Debug.Log("[FloorShots] Done: " + dir);
            Destroy(gameObject);
        }

        static void Pose(Camera cam, Vector3 pos, Vector3 look, float fov)
        {
            cam.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(look - pos, Vector3.up));
            cam.fieldOfView = fov;
            cam.nearClipPlane = 0.005f;
            cam.farClipPlane = 50f;
        }

        static IEnumerator Settle()
        {
            for (int i = 0; i < 6; i++) yield return null;
        }

        static IEnumerator Capture(string dir, string name)
        {
            yield return new WaitForEndOfFrame();
            ScreenCapture.CaptureScreenshot(Path.Combine(dir, name + ".png"));
            yield return null;
            yield return null;
        }
    }
}
