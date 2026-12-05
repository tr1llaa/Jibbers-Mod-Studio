namespace JibbersGraphics;

// Reversible overlay which follows changing native state without accumulating.
internal sealed class NativeValueOverlay<T> {
 readonly Func<T,T,bool> same;
 T baseline=default!, applied=default!;
 bool owned;
 public NativeValueOverlay(Func<T,T,bool> same){this.same=same;}
 public void Apply(Func<T> read,Action<T> write,Func<T,T> transform){
  T current=read();
  if(!owned||!same(current,applied))baseline=current;
  T target=transform(baseline);
  if(!same(current,target))write(target);
  applied=read();owned=true;
 }
 public void Restore(Func<T> read,Action<T> write){
  if(!owned)return;
  if(same(read(),applied)&&!same(applied,baseline))write(baseline);
  owned=false;
 }
 public void Forget()=>owned=false;
}
