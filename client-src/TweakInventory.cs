// Allowlist from the verified live tweak-values inventory.
public sealed partial class MenuPlugin {
 static readonly (string group,string[] fields)[] ParityGroups={
  ("GeneralTweak",new[]{"gravity","airDrag","tuckedAirDrag"}),
  ("RagdollTweak",new[]{"strength","dampRatio","controlSpeed","knockoutSpeedMultiplier","knockoutHardSurfaceMultiplier","enableAutoLook","lookTorsoShare","ropeGrabBreakForce"}),
  ("SkiTweak",new[]{"stiffness","damping","stiffnessFalloff","baseFriction","upsideDownFriction","minSideSpeed","maxPressure","maxFriction","rockFrictionMultiplier","rockGripMultiplier","maxForce","tailMultiplier","downdraft","groundedTipIgnore","breakTorque"}),
  ("StabilizerTweak",new[]{"upwardStrength","forwardStrength","speedMultiplier","maxSpeed","forwardLean","switchAngleOffset","noseButterLean","tailButterLean","butterVelocityLean","butterUpwardMultiplier","butterForwardMultiplier","butterMaxSpeedMultiplier","butterTiltOnly","opposedSticksDisable","uprightOnlyWithoutContact","smoothAlign","alignResponse","alignSpeed","alignDamping","alignMaxTorque"}),
  ("JibTweak",new[]{"railBalance","magnetMinDot","magnetStrength","magnetDamper","turnSpeed","leanAmount","tipIgnore","centerStrength","centerDamping","maxCenterAccel","uprightStrength","uprightDamping","maxTorque","leanAngle","leanSpeed","exitDamping","exitTime"}),
  ("SteeringTweak",new[]{"strength","drag","maxSlip","sideLean","turnSpeed","butterSpin","butterTurnSpeed","butterSpinSpeed","revertTurnSpeed","brakeStrength","accelerationStrength"}),
  ("EffortTweak",new[]{"baseline","relaxThreshold","relaxSpeed","gainSpeed","velocityWeight"}),
  ("IntentTweak",new[]{"riding","jibbing","buttering","steering","accelerating","setting","airborne","tucking","grabbing","landing","reaching"}),
  ("PowderTweak",new[]{"enableDrag","bodyDrag","skiDrag"}),
  ("JumpTweak",new[]{"strengthMin","strengthMax","releaseDuration","jibPositionCorrection","jibLeanInfluence","scissorSpin","mode","chargeDuration","balancedPop"}),
  ("TakeoffStabilizerTweak",new[]{"enabled","maxAngle","strength","damping","duration","rampTime","lean"}),
  ("StraightAirTweak",new[]{"enabled","deadzone","spinDamping","uprightStrength","maxTorque","grabEase"}),
  ("LandingAssistantTweak",new[]{"assist","ignoreJibs","minAirTime","minGroundDistance","lookaheadTime","cone","strength","maxSpeed","hipInfluence","lean","smoothAssist","assistResponse","assistDamping","assistMaxTorque","butterLanding","butterLandingTime","butterBlendTime","butterMinUpDot","butterMaxTiltSpeed","enableDamper","damperMaxTime","damperMaxSpeed","damperStrength"}),
  ("AfterbangTweak",new[]{"minAirTime","landPoseDuration","partDelay","partInfluence","settleTime"}),
  ("OnFootTweak",new[]{"maxSpeed","forwardAcceleration","brakeSpeed","backwardMultiplier","turnRate","turnRateStill","rideHeight","jumpChargeSlowdown","runJumpBoost","hoverRange","hoverStiffness","hoverDamping","hoverMaxAcceleration","uprightStrength","uprightDamping","turnStrength","turnDamping","animationSpeed","minUpDot","groundedSmoothTime","summonStiffness","summonDamping","summonAcceleration","summonSpinDamping"}),
 };
}
