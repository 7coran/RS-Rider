for f in mesh/Ground_*L0.npz; do n=$(basename $f .npz); echo "${n:7:5} 0 4096"; done > jobs
for f in mesh/Ground_*L[123].npz; do n=$(basename $f .npz); echo "${n:7:5} ${n:14:1} 2048"; done >> jobs
xargs -P4 -L1 python3 ground.py < jobs
