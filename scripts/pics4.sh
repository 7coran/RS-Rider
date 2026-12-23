cd /home/user/rsr; S=/home/user/rs-rider/Engine/bin/Release/net10.0/Sapien
M="SunWay=-0.661:0.545:-0.516,Clouds=0.15,FogThick=0.0004"
f(){ timeout 900 $S stream out/$1 -packs packs -level levels/gielinor -from $2 -to $3 -size 1280x720 -mb 900 -fine -mood $M > $1.log 2>&1; echo $1 $? >> pics4.log; }
rm -f pics4.log; f n3 -96,5.5,40 -98,4.2,47; f n1 6.5,4.475,-4.6 0.69,4.86,3.53
