using UnityEngine;

namespace CosmicCargo.Motion
{
    // Original artwork calibration, presentation only. Never settles rewards or invokes buttons.
    public sealed class WinMultiplierPointer : MonoBehaviour
    {
        public RectTransform ribbon;
        public Vector2[] normalizedCenters = {
            new Vector2(.14690722f,.09732510f), new Vector2(.37886598f,.23518519f),
            new Vector2(.61855670f,.23189300f), new Vector2(.85223368f,.09691358f) };
        public Vector2 normalizedTip = new Vector2(.48913043f,.00980392f);
        public float legDuration = .48f, tipGap = -.8f, maximumTilt = 14f;
        [SerializeField] private Vector3 reelNeutralEuler = new Vector3(180, 0, 0);
        public float PathT { get; private set; }
        public float TiltDegrees { get; private set; }
        private Vector3 neutralPosition;
        private Quaternion neutralRotation, ribbonRelativeRotation;
        private float elapsed;
        private bool initialized;
        private RectTransform reelTip;
        private float reelSweepSpan;
        private bool suspended;

        private void Awake() { Initialize(); }
        private void Initialize()
        {
            if (initialized) return;
            neutralPosition = transform.localPosition;
            neutralRotation = transform.localRotation;
            ribbonRelativeRotation = ribbon ? Quaternion.Inverse(ribbon.rotation) * transform.rotation : neutralRotation;
            initialized = true;
        }
        private void OnEnable()
        {
            Initialize();
            elapsed = 0;
            if (reelTip) RestoreReelTip();
            else Tick(0);
        }
        private void Update() { if (!suspended) Tick(Time.unscaledDeltaTime); }
        private void OnApplicationPause(bool paused) => suspended = paused;

        private Vector2 Tangent(int index)
        {
            if (index == 0) return 1.5f * (normalizedCenters[1]-normalizedCenters[0]) - .5f * (normalizedCenters[2]-normalizedCenters[1]);
            if (index == 3) return 1.5f * (normalizedCenters[3]-normalizedCenters[2]) - .5f * (normalizedCenters[2]-normalizedCenters[1]);
            return .5f * (normalizedCenters[index+1]-normalizedCenters[index-1]);
        }
        public Vector2 EvaluatePath(float t, out Vector2 tangent)
        {
            float leg = Mathf.Clamp01(t) * 3;
            int from = Mathf.Min(2,Mathf.FloorToInt(leg));
            float u=leg-from, u2=u*u, u3=u2*u;
            Vector2 a=normalizedCenters[from], b=normalizedCenters[from+1], m0=Tangent(from), m1=Tangent(from+1);
            tangent=(6*u2-6*u)*a+(3*u2-4*u+1)*m0+(-6*u2+6*u)*b+(3*u2-2*u)*m1;
            return (2*u3-3*u2+1)*a+(u3-2*u2+u)*m0+(-2*u3+3*u2)*b+(u3-u2)*m1;
        }
        // Keep the original .48s knot arrivals, but turn smoothly only at the two endpoints.
        private static float EaseEndpoints(float t)
        {
            const float edge=.1f;
            if(t>1-edge) return 1-EaseEndpoints(1-t);
            return t<edge ? 2*t*t/edge-t*t*t/(edge*edge) : t;
        }
        public void Tick(float delta)
        {
            if (!isActiveAndEnabled) return;
            if (reelTip)
            {
                if (reelSweepSpan <= 0) return;
                PathT = MotionRuntime.Reduced ? .5f : AdvanceSweep(delta);
                PlaceReelTip(Mathf.Lerp(-reelSweepSpan, reelSweepSpan, PathT));
                return;
            }
            if (!ribbon || normalizedCenters == null || normalizedCenters.Length != 4) return;
            Initialize();
            PathT = AdvanceSweep(MotionRuntime.Reduced ? 0 : delta);
            Vector2 derivative;
            Vector2 point=EvaluatePath(PathT,out derivative);
            var rect=ribbon.rect;
            Vector2 tangent=new Vector2(derivative.x*rect.width,derivative.y*rect.height).normalized;
            Vector2 normal=new Vector2(-tangent.y,tangent.x);
            Vector3 edgePoint=new Vector3(rect.xMin+point.x*rect.width,rect.yMin+point.y*rect.height,0);
            TiltDegrees=Mathf.Clamp(Mathf.Atan2(tangent.y,tangent.x)*Mathf.Rad2Deg,-maximumTilt,maximumTilt);
            transform.rotation=ribbon.rotation*Quaternion.AngleAxis(TiltDegrees,Vector3.forward)*ribbonRelativeRotation;
            var pointer=(RectTransform)transform;
            // Original arrow alpha128 height:147/153 pixels. Penetrate one third of
            // the visible head along the curved border normal, including rotated-tip compensation.
            var headAxis=ribbon.InverseTransformVector(transform.TransformVector(Vector3.up*(pointer.rect.height*147f/153f)));
            float overlap=Mathf.Abs(Vector3.Dot(headAxis,normal))/3f;
            Vector3 tipWorld=ribbon.TransformPoint(edgePoint+(Vector3)(normal*(overlap-tipGap)));
            PlaceTip(tipWorld);
        }

        private void PlaceTip(Vector3 world)
        {
            var rect = ((RectTransform)transform).rect;
            var localTip = new Vector3(rect.xMin + normalizedTip.x * rect.width, rect.yMin + normalizedTip.y * rect.height);
            transform.position = world - transform.TransformVector(localTip);
        }

        private float AdvanceSweep(float delta)
        {
            float duration = Mathf.Max(.05f, legDuration);
            elapsed = Mathf.Repeat(elapsed + Mathf.Max(0, delta), duration * 6);
            return EaseEndpoints(Mathf.PingPong(elapsed / (duration * 3), 1));
        }

        internal void SetReelTip(RectTransform tip, float sweepSpan = 0)
        {
            reelTip = tip;
            reelSweepSpan = sweepSpan;
            elapsed = 0;
            if (isActiveAndEnabled) RestoreReelTip();
        }

        private void RestoreReelTip()
        {
            if (!reelTip) return;
            PathT = reelSweepSpan > 0 && !MotionRuntime.Reduced ? 0 : .5f;
            PlaceReelTip(Mathf.Lerp(-reelSweepSpan, reelSweepSpan, PathT));
        }

        private void PlaceReelTip(float x)
        {
            TiltDegrees = 0;
            transform.rotation = reelTip.rotation * Quaternion.Euler(reelNeutralEuler);
            PlaceTip(reelTip.TransformPoint(new Vector3(x, 0, 0)));
        }
        private void OnDisable()
        {
            elapsed=PathT=TiltDegrees=0;
            if(initialized) { transform.localPosition=neutralPosition; transform.localRotation=neutralRotation; }
        }
    }
}
