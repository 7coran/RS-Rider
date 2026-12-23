S=/home/user/rs-rider/Engine/bin/Release/net10.0/Sapien
M="SunWay=-0.661:0.545:-0.516,Clouds=0.15,FogThick=0.0004"
echo start > pics2.log
timeout 600 $S stream out/sqf -packs packs -level levels/gielinor -from 6.5,4.475,-4.6 -to 0.69,4.86,3.53 -size 960x540 -mb 500 -fine -mood $M > sqf.log 2>&1; echo sqf $? >> pics2.log
