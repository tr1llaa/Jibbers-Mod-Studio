"""Browse categories describe gear, not whether a package can be activated."""
import re

# 'Ski' and 'Snowboard' can also be sport tags on poles, bindings or boots.
GROUPS = {
    'Hats & Helmets': ('hat','helmet','beanie','cap'), 'Goggles': ('glasses','goggles'),
    'Tops': ('top','hoodie','jacket','shirt','sweater'), 'Pants': ('pants','trousers','snowpants'),
    'Gloves': ('gloves','mittens','mitts'), 'Skis': ('skis',), 'Snowboards': ('board',),
    'Boots': ('boots','board boots','ski boots'), 'Bindings': ('bindings','board bindings','ski bindings'),
    'Poles': ('poles',), 'Accessories': ('accessory','accessories','balaclava','backpack'),
}
SECTIONS=('All gear',*GROUPS,'Other gear')

def categories(item):
    tags={str(t).strip().casefold() for t in item.get('tags',())}
    result=[k for k,words in GROUPS.items() if tags.intersection(words)]
    if result:return result
    if tags & {'ski','snowboard'}:return [k for t,k in [('ski','Skis'),('snowboard','Snowboards')] if t in tags]
    # Be conservative with untagged uploads: a brand by itself is not a gear type.
    name=re.sub(r'([a-z])([A-Z])',r'\1 \2',item.get('name','')).casefold()
    words=set(re.findall(r'[a-z]+',name));return [k for k,aliases in GROUPS.items() if words.intersection(aliases)] or ['Other gear']

def gear_items(lib,refresh=False):
    by_id={}
    for feed in ('Skin','Model'):
        for item in lib.catalog(feed,refresh=refresh):
            key=str(item['id'])
            if key not in by_id:by_id[key]=dict(item)
            else:by_id[key]['tags']=list(dict.fromkeys([*by_id[key].get('tags',[]),*item.get('tags',[])]))
    return sorted(by_id.values(),key=lambda x:(x.get('name','').casefold(),str(x['id'])))
