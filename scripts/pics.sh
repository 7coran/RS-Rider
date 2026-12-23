S=/home/user/rs-rider/Engine/bin/Release/net10.0/Sapien
M="SunWay=-0.661:0.545:-0.516,Clouds=0.15,FogThick=0.0004"
p(){ timeout 900 $S stream out/$1 -packs packs -level levels/$2 -from $3 -to $4 -size $5 -mb 1536 $6 $7 $8 > $1.log 2>&1; echo "$1 $?" >> pics.log; }
rm -f pics.log
p chars rscheck 0,6,17 0,0.6,5 1600x900
p sq gielinor 6.5,4.475,-4.6 0.69,4.86,3.53 960x540
p sqf gielinor 6.5,4.475,-4.6 0.69,4.86,3.53 960x540 -fine -mood $M
p wildf gielinor 27,11.56,84 26.35,10.31,93.9 960x540 -fine -mood $M
