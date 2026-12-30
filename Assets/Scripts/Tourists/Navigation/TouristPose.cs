using System.Linq;
using UnityEngine;
using UnityEngine.AI;

// Pose the Shawk stickman's bind skeleton. Navigation is the only source of motion.
public sealed class TouristPose : MonoBehaviour
{
    [SerializeField] private Transform model;
    [SerializeField, Min(.1f)] private float stepLength = .31f;
    private static readonly Color32[] Shirts =
    {
        new(38, 173, 183, 255), new(249, 104, 76, 255), new(255, 189, 50, 255),
        new(95, 131, 224, 255), new(146, 196, 74, 255), new(191, 108, 186, 255)
    };
    private static int nextShirt;

    private sealed class Limb
    {
        private readonly Transform upper, lower, tip;
        private readonly Quaternion upperRest, lowerRest, tipRest;
        private readonly Vector3 upperAxis, lowerAxis;
        private readonly float a, b;

        public Limb(Transform root, Transform upper, Transform lower, Transform tip)
        {
            this.upper = upper;
            this.lower = lower;
            this.tip = tip;
            Quaternion inv = Quaternion.Inverse(root.rotation);
            upperRest = inv * upper.rotation;
            lowerRest = inv * lower.rotation;
            tipRest = inv * tip.rotation;
            upperAxis = inv * (lower.position - upper.position);
            lowerAxis = inv * (tip.position - lower.position);
            a = upperAxis.magnitude;
            b = lowerAxis.magnitude;
        }

        public void Aim(Quaternion facing, Vector3 thigh, Vector3 shin, Quaternion end)
        {
            upper.rotation = facing * Quaternion.FromToRotation(upperAxis, thigh) * upperRest;
            lower.rotation = facing * Quaternion.FromToRotation(lowerAxis, shin) * lowerRest;
            tip.rotation = facing * end * tipRest;
        }

        public void Step(Quaternion facing, float phase, float stride, float weight, float drop)
        {
            // The planted foot moves back by exactly the distance travelled.
            float swing = Mathf.Max(0, (phase - .5f) * 2);
            float forward = phase <= .5f ? .5f - 2 * phase : Mathf.SmoothStep(-.5f, .5f, swing);
            float lift = Mathf.Sin(swing * Mathf.PI) * weight;
            Vector3 ankle = new Vector3(0, -.997f * (a + b) + drop + .067f * lift, stride * forward);
            float d = Mathf.Min(ankle.magnitude, a + b);
            float along = (a * a - b * b + d * d) / (2 * d);
            Vector3 knee = ankle.normalized * along + Vector3.Cross(ankle.normalized, Vector3.right)
                * Mathf.Sqrt(Mathf.Max(0, a * a - along * along));
            Aim(facing, knee, ankle - knee, Quaternion.Euler(14 * lift, 0, 0));
        }
    }

    private readonly Limb[] legs = new Limb[2], arms = new Limb[2];
    private NavMeshAgent agent;
    private Transform spine;
    private Quaternion spineRest;
    private Vector3 previous, rest;
    private float phase, weight, seatedTime;
    private bool sitting;

    private void Awake()
    {
        agent = GetComponent<NavMeshAgent>();
        var clothes = new MaterialPropertyBlock();
        clothes.SetColor("_BaseColor", Shirts[nextShirt]);
        nextShirt = (nextShirt + 1) % Shirts.Length;
        model.GetComponentInChildren<SkinnedMeshRenderer>().SetPropertyBlock(clothes, 1);
        previous = transform.position;
        rest = model.localPosition;
        var bones = model.GetComponentsInChildren<Transform>(true);
        Transform Bone(string key) => bones.First(b => b.name == key);
        spine = Bone("Spine");
        spineRest = spine.localRotation;
        for (int i = 0; i < 2; i++)
        {
            string side = i == 0 ? "Left" : "Right";
            legs[i] = new Limb(transform, Bone(side+"UpLeg"), Bone(side+"Leg"), Bone(side+"Foot"));
            arms[i] = new Limb(transform, Bone(side+"Arm"), Bone(side+"ForeArm"), Bone(side+"Hand"));
        }
        LateUpdate();
    }

    public void SetSeated(bool value)
    {
        sitting = value;
        previous = transform.position;
        seatedTime = weight = 0;
    }

    private void LateUpdate()
    {
        Vector3 delta = transform.position - previous;
        previous = transform.position;
        if (!agent.enabled && !sitting) return;
        float distance = new Vector2(delta.x, delta.z).magnitude;
        if (distance > .8f) distance = 0; // warp
        float dt = Time.deltaTime;
        if (!sitting) phase = Mathf.Repeat(phase + distance / (2 * stepLength), 1);
        if (dt > 0) weight = Mathf.MoveTowards(weight, Mathf.Clamp01(distance / (dt * .32f)), dt * 8);
        float wave = Mathf.Cos(phase * 2 * Mathf.PI);
        float drop = (.012f + .026f * wave * wave) * weight;
        float sit = 0;
        if (sitting)
        {
            seatedTime += dt;
            sit = Mathf.SmoothStep(0, 1, seatedTime / .35f);
        }
        Quaternion facing = transform.rotation;
        model.localPosition = sitting
            ? Vector3.up * (Mathf.Lerp(-.22f, -.325f, sit) / transform.lossyScale.y)
            : rest - Vector3.up * (drop / transform.lossyScale.y);
        spine.localRotation = spineRest * Quaternion.Euler(0, 5 * wave * weight, 0);
        for (int i = 0; i < 2; i++)
        {
            float side = i == 0 ? -1 : 1;
            if (sitting)
                legs[i].Aim(facing, new Vector3(0, sit - 1, 1), new Vector3(0, -1, .1f), Quaternion.identity);
            else
                legs[i].Step(facing, Mathf.Repeat(phase + i * .5f, 1), stepLength * weight, weight, drop);

            float swing = side * wave * weight * .39f;
            Vector3 arm = new Vector3(side * .18f, -1, sitting ? .38f : swing - .1f);
            Vector3 forearm = new Vector3(side * .05f, sitting ? -.12f : -1, sitting ? 1 : swing + .22f);
            arms[i].Aim(facing, arm, forearm, Quaternion.FromToRotation(Vector3.right * side, forearm));
        }
    }
}
