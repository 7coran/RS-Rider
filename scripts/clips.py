# which of the maker's clips a character gets, under the names our game asks for
import re
HUM=dict(walk='HUMAN_WALK_F',run='HUMAN_RUNNING',punch='HUMAN_UNARMEDPUNCH',kick='HUMAN_UNARMEDKICK',block='HUMAN_UNARMEDBLOCK',death='HUMAN_DEATH',sit='HUMAN_SITTINGDOWN_READY',
 eat='HUMAN_EAT',stab='HUMAN_SWORD_STAB',slash='HUMAN_SWORD_SLASH',parry='HUMAN_SWORD_BLOCK',cast='HUMAN_CASTSTRIKE',ready='HUMAN_READY')
OWN=[ # name, patterns from the best to the last
 ('walk',r'COMBAT_2012_CASUAL_ARMED_WALK$|IMP_2023_WALK$|.*_WALK$|.*_WALK_NOSHIELD|.*WALK_MIRRORED|BIRD_DUCK_WALK|CHICKEN_UPDATE_CRAWL|.*WALK_F_WITH.*'),
 ('run',r'COMBAT_2012_CASUAL_ARMED_RUN$|IMP_2023_RUN$|.*_RUN$|.*RUN_MIRRORED'),
 ('attack',r'BARROW_DHAROK_SLASH|HUMAN_DHSWORD_SLASH|.*BASIC_SEVER|SEERS_GUARD_ATTACK_NOSHIELD|SEERS_GUARD_ATTACK|HUMAN_SKELETON_ATTACK_SLASH_MELEE|IMP_2019_ATTACK|HUMAN_STAFF_POUND|.*ATTACK_MELEE|.*(?<!SPECIAL)_ATTACK$|.*_ATTACK_MIRRORED'),
 ('attack_2',r'BARROW_DHAROK_CRUSH|HUMAN_DHSWORD_CHOP|.*BASIC_STRIKE|HUMAN_SKELETON_ATTACK_CRUSH_MELEE|IMP_2019_SPECIAL_ATTACK|.*ATTACK_ALTERNATIVE_MIRRORED|HUMAN_CASTZAP|.*_SPECIAL_ATTACK'),
 ('attack_3',r'.*BASIC_BACKHAND|HUMAN_SKELETON_ATTACK_MELEE_UNARMED|HUMAN_CASTCURSE|.*EXPLODE_MIRRORED'),
 ('attack_4',r'HUMAN_SKELETON_SPECIAL_SLASH_ATTACK'),('shoot',r'HUMAN_SKELETON_ATTACK_RANGE'),('throw',r'HUMAN_SKELETON_ATTACK_THROW_SKULL'),('cast',r'HUMAN_SKELETON_ATTACK_MAGIC'),('heal','HUMAN_CASTHEAL'),('bananas','HUMAN_CASTBONESTOBANANAS'),
 ('hit',r'.*FLINCH|.*DEFEND_NOSHIELD|.*_DEFEND|HUMAN_DHSWORD_BLOCK|.*IMPACT_MIRRORED'),
 ('death',r'COMBAT_2012_DEATH_SLASH|SEERS_GUARD_DEATH_NOSHIELD|HUMAN_SKELETON_DEATH|.*_DEATH|.*DEATH_MIRRORED'),('dead',r'BEAR_UPDATE_DEAD_IDLE'),
 ('appear',r'IMP_2023_SPAWN|.*_SPAWN|.*SPAWN_MIRRORED|.*SUMMONING'),('vanish',r'IMP_2023_DESPAWN|.*DESPAWN'),
 ('fight_ready',r'COMBAT_2012_COMBAT_READY|HUMAN_DH_WEAPON_READY|HUMAN_STAFFREADY'),('fight_walk',r'COMBAT_2012_COMBAT_WALK|HUMAN_DH_WEAPON_WALK'),('fight_run',r'COMBAT_2012_COMBAT_RUN|HUMAN_DH_WEAPON_RUN'),
 ('sit',r'HUMAN_SKELETON_SITTING_IDLE_A'),('slumped',r'HUMAN_SKELETON_SLUMPED_ON_FLOOR_POSE'),('get_up_slumped',r'HUMAN_SKELETON_SLUMPED_ON_FLOOR_TO_IDLE'),
 ('swim',r'BIRD_DUCK_SWIMMING'),('swim_still',r'BIRD_DUCK_SWIMMING_IDLE'),('sweep',r'FAI_VARROCK_BROOMING'),('speak',r'.*IDLE_TO_SPEAK'),('speak_end',r'.*SPEAK_TO_IDLE'),
 ('ring_bell','TOWN_CRIER_BELL_RING'),('read_book','TOWN_CRIER_BOOK'),('show_book','TOWN_CRIER_SHOW_BOOK'),('scratch_head','TOWN_CRIER_SCRATCH_HEAD'),('cry','CHILD_UPDATE_CRY'),
 ('fidget',r'IMP_2023_IDLE_EXTRA|BIRD_DUCK_IDLE_EXTRA|.*(IDLE|READY)_EXTRA(_MIRRORED|_NEW_KIT)?'),('emote',r'(RUNE|RAT|BIRD|IMP).*_EMOTE')]
LOOPS={'stand','ready','walk','run','fight_ready','fight_walk','fight_run','sit','swim','swim_still','sweep','dead','slumped','dance'}
def choose(names):
    names=list(names); got={}; free=[n for n in names if n not in HUM.values() and not n.startswith('EMOTE_')]
    for k,pat in OWN:
        for p in pat.split('|') if '(' not in pat else sum(([q] if '(' in q or not q else [q] for q in re.split(r'\|(?![^(]*\))',pat)),[]):
            m=[n for n in free if re.fullmatch(p,n) and n not in got.values()]
            if m: got[k]=m[0]; break
    for k,n in HUM.items():
        if n in names and k not in got: got[k]=n
    for a,b in (('attack','punch'),('attack_2','kick'),('hit','block')):
        if a not in got and b in got: got[a]=got.pop(b)
    for n in names:
        if n.startswith('EMOTE_'): got.setdefault(n[6:].lower().replace('jump_with_joy','jump_for_joy'),n)
    return got
if __name__=='__main__':
    import csv,collections,sys
    d=collections.defaultdict(list); s={}
    for x in csv.DictReader(open(sys.argv[1],encoding='utf-8-sig')): d[x['Character']].append(x['Animation']); s[x['Character'],x['Animation']]=float(x['Seconds'])
    tot=0;seen=set();n=0
    for c,a in d.items():
        g=choose(a); tot+=sum(s[c,x] for x in g.values()); n+=len(g); key=tuple(g.items())
        if key not in seen: seen.add(key); print(c,{k:v for k,v in g.items() if v not in HUM.values() and not v.startswith('EMOTE')},'| left:',[x for x in a if x not in g.values()])
    print(n,tot)
