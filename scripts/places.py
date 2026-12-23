import numpy as np,json
A=np.load('area.npz');z=A['z']
P='''Varrock Square|square|3213,3428|24x24|four statues round a fountain, market stalls; centre of the town
South gate of Varrock|gate|3211,3381|6|road south to the dark wizards
East gate of Varrock|gate|3274,3428|5|road east to the dig site
West road entrance|road|3172,3427|8|open, no gate house; guards stand here
North gate of Varrock|gate|3245,3501|8|road to the Wilderness
Varrock Palace|big building|3214,3473|50x45|King Roald, Sir Prysin, Reldo in the library, Captain Rovin; 3 floors, ground floor furnished
Palace courtyard|yard|3213,3462|22x8|guards
Palace gardens and avenue|garden|3212,3447|60x25|two ring paths beside the avenue
West bank|bank|3185,3439|16x15|12 bankers
East bank|bank|3253,3421|8x8|5 bankers
Grand Exchange|market hall|3164,3489|52x60|walled park round an eight-sided hall; gate to the south 3164,3465
Museum|big building|3257,3449|20x14|curator, information clerk, 2 floors
Church (Father Lawrence)|church|3254,3480|11x16|altar, benches
Blue Moon Inn|inn|3225,3399|16x12|bartender position not marked, Dr Harlow and a cook inside
Jolly Boar Inn|inn|3280,3498|14x26|outside the walls to the north east; Black Knight at the door
Thessalia's clothes shop|shop|3205,3417|8x8|
Zaff's staffs|shop|3203,3433|6x6|
Horvik's armour|shop|3229,3437|7x8|anvils
Lowe's archery|shop|3232,3423|7x9|
Aubury's runes|shop|3253,3402|7x8|
Apothecary|shop|3195,3404|7x5|
Sword shop|shop|3204,3398|8x7|
General store|shop|3217,3414|8x10|
Tea stall|stall|3271,3412|4x3|
Fancy dress shop|shop|3281,3400|7x13|
Aris the fortune teller's tent|tent|3203,3424|6x6|
Phoenix gang side alley, south east corner|quarter|3245,3388|30x14|graveyard-like yard and bar at 3268,3390
Black Arm gang house|building|3185,3390|18x17|Katrine and 4 thieves
Gertrude's house|house|3152,3412|10x9|
Cooks' Guild|mill|3143,3449|11x11|head chef, two bankers, 3 upper floors
Champions' Guild|building|3191,3357|12x12|guildmaster, chickens
Large house west of the west bank|building|3157,3435|17x15|name not known to me
Sawmill|yard|3302,3492|12x12|
Earth altar ruins|altar|3306,3474|8x8|stone ring; RuneScape's place for it, not named in the file
Dark wizards' stone circle|fighting ground|3227,3369|13x13|10 wizards
Wheat and farm fields south|farm|3239,3345|40x20|master farmer; second field 3215,3345
Farmhouse south|building|3255,3355|15x12|
South east mine|mine|3286,3365|14x18|brown pit; rocks to be checked close up
South west mine|mine|3181,3371|14x12|
Pond south|water|3273,3344|11x9|
Archaeology Guild|big building|3320,3379|24x22|cut off at x 3328: the square east of it (3328-3391, 3328-3391) is missing from the files
Dig site and hills|hills|3355,3425|60x60|pits, bare hills, up to the east river
Temple-like ruin on the ridge|building|3359,3474|30x22|name uncertain
Barbarian Village|village|3081,3425|34x40|barbarians, Gunthor, huts, river bridge at 3105,3421
Draynor Manor|big building|3109,3359|38x20|house, dead garden, hedges; ghosts, skeleton, rats
Edgeville|village|3090,3500|50x45|bank 3095,3491, general store 3079,3509, jail 3109,3514
Edgeville monastery road house|building|3080,3458|10x9|name uncertain
Outlaw camp|fighting ground|3116,3474|14x10|10 outlaws
River Lum|water|3103,3440|15 wide|runs the whole height of the west side, then south east; bridges 3105,3421; 3151,3364; 3176,3352; 3130,3516
Fort Forinthry|fort|3303,3553|62x48|walls, gates south 3304,3531, east 3336,3549 and north 3282,3577, five buildings with open floors
Wilderness edge|border|3072-3391,3520-3535|320 long|no ditch and no wall; grass turns to grey ash
Zamorak mages' river head|landmark|3105,3554|10x10|
Forinthry skeleton crater|ruin|3087,3565|20x22|ring of broken walls, near 6 skeletons
Thug ruins|fighting ground|3176,3566|32x20|13 thugs
Green ponds|landmark|3158,3634|14x18|and 3152,3603; living grass in the ash
Small ruined platform|ruin|3156,3621|6x6|four pillars
Grizzly bear woods|fighting ground|3092,3602|30x20|dead trees
Black unicorn grounds|fighting ground|3105,3627|60x40|
Lava rivers|hazard|3250,3612|80x60|ring round the chaos temple; no way across seen from above except bridges to be checked
Chaos temple|temple|3240,3610|14x14|3 dark wizards, skeletons; inside the lava
Hill giants|fighting ground|3259,3627|16x12|2 giants
Red forest and ruined house|ruin|3286,3611|30x40|road from the fort runs through it to 3308,3634
Northern lake|water|3345,3590|60x90|ghost at 3345,3600, small building 3357,3610, causeway 3380,3612'''
o=open('/mnt/project-files/rs-rider/places.txt','w');w=lambda *a:print(*a,file=o)
w('RS RIDER: PLACES. Read from the ground, the buildings and where people stand; 2026-12-22')
w('Whole area 320 x 320 m, game tiles x 3072-3391 (east), y 3328-3647 (north), 1 tile = 1 m. Engine metres: x = tile x - 3212.5, z = tile y - 3427.5, so Varrock Square is near 0,0.')
w('MISSING: the square x 3328-3391, y 3328-3391 (south east corner) is not in the files. Beyond the edge there is only rough far scenery to look at.')
w('Object names: none. Everything on a 64 m square and floor is one merged mesh, so the file can not say "this is an oven" or "this is an iron rock". Names here come from my knowledge of the game map at these positions plus who stands there. "Uncertain" says so.')
w('Buildings have insides with furniture on the ground floor, upper floors and roofs are separate parts.')
w('Sizes are rough, east x north in metres. h = height of the ground there.\n')
for l in P.splitlines():
    n,k,at,s,t=l.split('|'); 
    if '-' in at: w(f'{n} | {k} | tiles {at} | {s} | {t}'); continue
    x,y=map(int,at.split(',')); c=z[(y-3328)*4-8:(y-3328)*4+12,(x-3072)*4-8:(x-3072)*4+12]; c=c[c>-90]
    w(f"{n} | {k} | tile {at} | engine {x-3212.5:.0f},{y-3427.5:.0f} | {s} m | h {np.median(c) if len(c) else float('nan'):.1f} | {t}")
w('\nHILLS (highest and lowest ground per 64 m square, metres)')
for b in range(56,51,-1):
    for a in range(48,53):
        c=z[(b-52)*256:(b-51)*256,(a-48)*256:(a-47)*256]; c=c[c>-90]
        if len(c): 
            i=np.argmax(np.where(z[(b-52)*256:(b-51)*256,(a-48)*256:(a-47)*256]>-90,z[(b-52)*256:(b-51)*256,(a-48)*256:(a-47)*256],-99)); w(f'x {a*64}-{a*64+63}, y {b*64}-{b*64+63}: {c.min():.1f} to {c.max():.1f}, middle {np.median(c):.1f}, highest at tile {a*64+i%256//4},{b*64+i//256//4}')
o.close()
