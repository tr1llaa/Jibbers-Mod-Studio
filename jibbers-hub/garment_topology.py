"""Independent garment topology from the sender's verified piece definition.
This is panel-space geometry, not a replacement for native cloth simulation.
"""
import math
MAX_POINTS=4096
MAX_TRIANGLES=8192
def cross(a,b,c):
    return (b[0]-a[0])*(c[1]-a[1])-(b[1]-a[1])*(c[0]-a[0])
def area(points):
    return sum(a[0]*b[1]-b[0]*a[1] for a,b in zip(points,points[1:]+points[:1]))/2
def triangulate(points):
    # Preserve original indices, including seam and pin references.
    ring=[]
    for i,p in enumerate(points):
        if not ring or math.dist(p,points[ring[-1]])>1e-8:ring.append(i)
    if len(ring)>1 and math.dist(points[ring[0]],points[ring[-1]])<=1e-8:ring.pop()
    if len(ring)<3:raise ValueError('Degenerate panel')
    if area([points[i] for i in ring])<0:ring.reverse()
    result=[]
    while len(ring)>3:
        found=False
        for k,b in enumerate(ring):
            a,c=ring[k-1],ring[(k+1)%len(ring)]
            pa,pb,pc=points[a],points[b],points[c]
            turn=cross(pa,pb,pc)
            if abs(turn)<1e-12 and (pb[0]-pa[0])*(pb[0]-pc[0])+(pb[1]-pa[1])*(pb[1]-pc[1])<=0:
                ring.pop(k);found=True;break
            if turn<=1e-12:continue
            if any(min(cross(pa,pb,points[i]),cross(pb,pc,points[i]),cross(pc,pa,points[i]))>=-1e-12 for i in ring if i not in (a,b,c)):continue
            result.extend((a,b,c));ring.pop(k);found=True;break
        if not found:raise ValueError('Panel contour cannot be triangulated safely')
    if cross(*(points[i] for i in ring))>1e-12:result.extend(ring)
    expected=abs(area(points))
    measured=sum(abs(cross(*(points[i] for i in result[j:j+3])))/2 for j in range(0,len(result),3))
    if expected<1e-8 or abs(expected-measured)>max(1e-8,expected*1e-5):raise ValueError('Panel area mismatch')
    return result
def topology(data):
    panels=[];total=0;tris=0
    for i in range(data['panels-count']):
        panel=data['panels']['item-'+str(i)]
        n=panel['points-count']
        if type(n) is not int or not 3<=n<=1024 or len(panel['points'])!=n:raise ValueError('Invalid panel contour')
        points=[];ids=[]
        for j in range(n):
            p=panel['points']['item-'+str(j)]
            uv=(float(p['uv-x']),float(p['uv-y']))
            if any(not math.isfinite(x) or not -0.01<=x<=1.01 for x in uv):raise ValueError('Invalid UV')
            points.append(uv);ids.append(p['id'])
        indices=triangulate(points)
        total+=n;tris+=len(indices)//3
        if total>MAX_POINTS or tris>MAX_TRIANGLES:raise ValueError('Garment topology budget exceeded')
        panels.append({'name':panel.get('name',''),'uv':points,'point_ids':ids,'triangles':indices,
            'offset':[panel.get('offset-'+a,0) for a in 'xyz'],'rotation':[panel.get('rotation-'+a,0) for a in 'xyz'],
            'scale':[panel.get('scale-'+a,1) for a in 'xy'],'curve':panel.get('curve',0),'wrap':panel.get('wrap',0),'taper':panel.get('taper',1)})
    # Retain original seam and attachment metadata; renderer must resolve native constraints.
    return {'version':1,'layer':data['layer'],'size':[data['size-x'],data['size-y']],'panels':panels,'seams':data['seams'],'pins':data['pins'],'angle_pins':data['angle-pins'],'vertices':total,'triangles':tris}
