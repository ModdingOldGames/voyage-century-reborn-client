using System;
using System.Collections.Generic;
using UnityEngine;

namespace OpenVCO.Game
{
    /// <summary>Transfer woman.BON model-space rotations to the imported character's own skin and bind pose.</summary>
    internal sealed class PlayerRigRetarget
    {
        struct Link
        {
            public Transform Driver, Target;
            public Quaternion RotationOffset;
            public Vector3 PositionOffset;
            public bool MatchPosition;
        }

        readonly List<Link> _links = new List<Link>();
        struct Bend
        {
            public Transform Parent, Child, Middle;
            public Quaternion ChildInParentBind;
        }
        readonly Transform[,] _fingerHinges = new Transform[2,4], _fingerEnds = new Transform[2,4];
        readonly List<Bend> _bends = new List<Bend>();
        readonly Transform _stage, _hips, _pelvis, _mover;
        readonly Vector3 _hipsRest, _pelvisRest;
        readonly float _rootScale;
        readonly Transform _cutlassThumb;
        readonly Quaternion _thumbRest;
        readonly Transform[] _arms = new Transform[2], _elbows = new Transform[2], _hands = new Transform[2];

        public PlayerRigRetarget(Transform stage, GameObject model, IReadOnlyList<Transform> bones)
        {
            if (bones.Count != 26 || bones[4].parent != bones[3] || bones[17].parent != bones[16])
                throw new InvalidOperationException("This character requires the 26-joint VCO female player skeleton.");
            _stage = stage;
            var targets = new Dictionary<string, Transform>();
            foreach (var t in model.GetComponentsInChildren<Transform>(true)) targets[t.name] = t;
            Transform Target(string name) => targets.TryGetValue(name, out var t) ? t :
                throw new InvalidOperationException("Missing imported joint " + name);
            _cutlassThumb = Target("LeftHandThumb2");
            _thumbRest = _cutlassThumb.localRotation;
            Quaternion Bind(string name, int index, string child = null, int driverChild = -1, Quaternion? inheritedAim = null, Vector3? bindPosition = null)
            {
                var target = Target(name);
                var driver = bones[index];
                // Align each long bone's anatomical axis. Both rigs face +Z but their rest elbow
                // and knee angles differ. Store offsets in driver space so stage turns compose once.
                var aim = inheritedAim ?? Quaternion.identity;
                if (child != null)
                    aim = Quaternion.FromToRotation(Target(child).position - target.position,
                                                    bones[driverChild].position - driver.position);
                _links.Add(new Link { Driver = driver, Target = target,
                    RotationOffset = Quaternion.Inverse(driver.rotation) * aim * target.rotation,
                    MatchPosition = bindPosition.HasValue,
                    PositionOffset = bindPosition.HasValue ? driver.InverseTransformPoint(bindPosition.Value) : Vector3.zero });
                return aim;
            }
            _hips = Target("Hips");
            _pelvis = bones[2];
            // The pelvis travel moves the lowest joint above both legs and spine. Rigs with Spine under Hips move Hips;
            // Skyrim rigs hang Hips (legs) and Spine side by side under "CME Body", and moving Hips alone dropped only
            // the legs: sitting and kneeling left the torso at standing height with the thighs stretched up to it.
            var spine = Target("Spine");
            _mover = _hips;
            while (_mover.parent != null && !spine.IsChildOf(_mover) && _mover.parent != model.transform) _mover = _mover.parent;
            if (!spine.IsChildOf(_mover)) _mover = _hips;
            _rootScale = stage.InverseTransformPoint(_hips.position).y / stage.InverseTransformPoint(_pelvis.position).y;
            _hipsRest = stage.InverseTransformPoint(_mover.position);
            _pelvisRest = stage.InverseTransformPoint(_pelvis.position);
            Bind("Hips", 2);
            Bind("Spine", 3);
            Bind("Spine1", 12);
            Bind("Spine2", 13);
            Bind("Neck", 14);
            Bind("Head", 15);
            void Side(string side, int leg, int shoulder)
            {
                int index=side=="Left"?0:1;
                _arms[index]=Target(side+"Arm");
                _elbows[index]=Target(side+"ForeArm");
                _hands[index]=Target(side+"Hand");
                Bind(side+"UpLeg", leg, side+"Leg", leg+1);
                Bind(side+"Leg", leg+1, side+"Foot", leg+2);
                Bind(side+"Foot", leg+2);
                Bind(side+"ToeBase", leg+3);
                Bind(side+"Shoulder", shoulder);
                Bind(side+"Arm", shoulder+1, side+"ForeArm", shoulder+2);
                var forearmAim = Bind(side+"ForeArm", shoulder+2, side+"Hand", shoulder+3);
                if (targets.ContainsKey("VCOGripBind") || targets.ContainsKey("VCOGripBindTpose"))
                {
                    // Keep LeftHand/RightHand hierarchically attached to ForeArm (rotation-only retarget)
                    // rather than overriding world position to nativeWrist, which pulled palms 4-5 cm
                    // backward behind the wrist and sleeve cuffs. For T-pose hand binds (VCOGripBindTpose),
                    // inherit forearmAim so the straight T-pose wrist rotates cleanly into native A-pose
                    // with zero wrist twist or skinning shear.
                    Quaternion? handAim = targets.ContainsKey("VCOGripBindTpose") ? forearmAim : (Quaternion?)null;
                    Bind(side+"Hand",shoulder+3,inheritedAim:handAim);
                    int finger=0;
                    foreach (string digit in new[]{"Index","Middle","Ring","Pinky"})
                    {
                        string middle=side+"Hand"+digit+"2";
                        Bind(middle,shoulder+4,inheritedAim:handAim);
                        _fingerHinges[index,finger]=Target(middle);
                        _fingerEnds[index,finger++]=Target(side+"Hand"+digit+"3");
                    }
                }
                else
                {
                    var aim=Bind(side+"Hand",shoulder+3,side+"HandMiddle1",shoulder+4);
                    foreach (string digit in new[]{"Thumb","Index","Middle","Ring","Pinky"})
                        Bind(side+"Hand"+digit+"1",shoulder+4,inheritedAim:aim);
                }
                foreach (var joint in new[]{"Arm","ForeArm"})
                {
                    if (!targets.TryGetValue(side+joint+"Bend",out var middle)) continue;
                    var child=Target(side+joint);
                    var parent=child.parent;
                    _bends.Add(new Bend{Parent=parent, Child=child, Middle=middle,
                        ChildInParentBind=Quaternion.Inverse(parent.rotation)*child.rotation});
                }
            }
            Side("Left",4,16);
            Side("Right",8,21);
        }

        public void Apply(int supportSide=-1, Vector3 nativeWristOffset=default, Vector3 cutlassAxis=default, float cutlassAngle=10f, Vector3 middleAxis=default, float middleAngle=0f)
        {
            _cutlassThumb.localRotation = cutlassAxis == Vector3.zero ? _thumbRest : _thumbRest * Quaternion.AngleAxis(cutlassAngle,cutlassAxis);
            _mover.position = _stage.TransformPoint(_hipsRest + _rootScale *
                (_stage.InverseTransformPoint(_pelvis.position) - _pelvisRest));
            foreach (var link in _links)
            {
                link.Target.rotation=link.Driver.rotation*link.RotationOffset;
                if(link.MatchPosition) link.Target.position=link.Driver.TransformPoint(link.PositionOffset);
            }
            var middleHinge = _fingerHinges[0,1];
            if (middleHinge && middleAngle != 0f)
                middleHinge.localRotation *= Quaternion.AngleAxis(middleAngle,middleAxis);
            if(supportSide>=0)
            {
                FitSupportArm(supportSide,nativeWristOffset);
                EaseSupportWrist(supportSide);
                CurlGripFingers(1-supportSide);
            }
            Twist();
        }

        void Twist()
        {
            foreach (var bend in _bends)
                bend.Middle.rotation=Quaternion.Slerp(bend.Parent.rotation*bend.ChildInParentBind,bend.Child.rotation,.5f);
        }

        public Transform Hand(int side) => _hands[side];

        /// <summary>Moves a hand and bends the arm after it; the hand keeps its turn. After Apply.</summary>
        public void MoveHand(int side, Vector3 by)
        {
            if(by.sqrMagnitude<1e-8f) return;
            BendArm(side,_hands[side].position+by-_arms[side].position);
            Twist();
        }

        public void FitCutlassGrip(bool newer, Vector3 indexAxis, float indexAngle, Vector3 ringAxis, float ringAngle)
        {
            if (!newer && _fingerHinges[0,0])
                _fingerHinges[0,0].localRotation *= Quaternion.AngleAxis(indexAngle,indexAxis);
            if (_fingerHinges[0,2])
                _fingerHinges[0,2].localRotation *= Quaternion.AngleAxis(ringAngle,ringAxis);
        }
        void CurlGripFingers(int side)
        {
            for(int i=0;i<4;i++)
            {
                var hinge=_fingerHinges[side,i];
                if(!hinge) continue;
                var along=_fingerEnds[side,i].position-hinge.position;
                var towardPalm=_hands[side].position-hinge.position;
                var bend=Quaternion.FromToRotation(along,towardPalm);
                hinge.rotation=Quaternion.RotateTowards(Quaternion.identity,bend,(i==0 || i==3)?10f:35f)*hinge.rotation;
            }
        }

        void EaseSupportWrist(int side)
        {
            var hinge=_fingerHinges[side,1];
            if(!hinge) return;
            var hand=_hands[side];
            var palm=hinge.parent.position-hand.position;
            var forearm=hand.position-_elbows[side].position;
            var excess=Mathf.Clamp(Vector3.Angle(palm,forearm)-30f,0f,15f);
            var towardForearm=Quaternion.FromToRotation(palm,forearm);
            hand.rotation=Quaternion.RotateTowards(Quaternion.identity,towardForearm,excess)*hand.rotation;
        }

        void FitSupportArm(int side, Vector3 nativeOffset)
        {
            var destination=_hands[1-side].position+nativeOffset;
            float blend=1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(.16f,.32f,nativeOffset.magnitude));
            if(blend<=0) return;
            BendArm(side,Vector3.Lerp(_hands[side].position,destination,blend)-_arms[side].position);
        }

        void BendArm(int side, Vector3 reach)
        {
            var upper=_arms[side]; var elbow=_elbows[side]; var hand=_hands[side];
            var axis=reach.normalized;
            var upperSegment=elbow.position-upper.position;
            var pole=Vector3.ProjectOnPlane(upperSegment,axis);
            if(pole.sqrMagnitude<1e-8f || reach.sqrMagnitude<1e-8f) return;
            float a=upperSegment.magnitude,b=(hand.position-elbow.position).magnitude;
            float length=Mathf.Clamp(reach.magnitude,Mathf.Abs(a-b)+.0001f,a+b-.0001f);
            float along=(a*a-b*b+length*length)/(2*length);
            var elbowVector=axis*along+pole.normalized*Mathf.Sqrt(Mathf.Max(0,a*a-along*along));
            var tip=upper.position+axis*length;
            var rotation=hand.rotation;
            upper.rotation=Quaternion.FromToRotation(upperSegment,elbowVector)*upper.rotation;
            elbow.rotation=Quaternion.FromToRotation(hand.position-elbow.position,tip-elbow.position)*elbow.rotation;
            hand.rotation=rotation;
        }


    }
}
