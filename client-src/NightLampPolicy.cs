namespace JibbersGraphics;
public static class NightLampPolicy {
 // No artificial clock assumptions; require both native sky darkness and below-horizon sun.
 public static bool IsNight(float blend,float sunY,bool wasNight){
  if(!float.IsFinite(blend)||!float.IsFinite(sunY)||blend<0||blend>1||sunY< -1.01f||sunY>1.01f)return false;
  return blend>=(wasNight?.45f:.55f)&&sunY<(wasNight?0f:-.025f);
 }
}
