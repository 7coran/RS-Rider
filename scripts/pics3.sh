S=/home/user/rs-rider/Engine/bin/Release/net10.0/Sapien
M="SunWay=-0.661:0.545:-0.516,Clouds=0.15,FogThick=0.0004"
f(){ timeout 400 $S stream out/$1 -packs packs -level levels/peopled -from $2 -to $3 -size 1280x720 -mb 600 -fine -mood $M > $1.log 2>&1; echo $1 $? >> pics3.log; }
rm -f pics3.log; f p1 6.5,4.475,-4.6 0.69,4.86,3.53; f p2 27,11.56,84 26.35,10.31,93.9; f p3 -96,5.5,40 -98,4.2,47
