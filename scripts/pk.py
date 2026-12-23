import tarfile,zstandard,sys
src,out=sys.argv[1:3]
with open(out,'wb') as f, zstandard.ZstdCompressor(level=6,threads=2).stream_writer(f) as z, tarfile.open(fileobj=z,mode='w|') as t: t.add(src)
