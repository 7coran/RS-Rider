import tarfile,zstandard,sys
src,out=sys.argv[1:3]
with open(out,'wb') as f, zstandard.ZstdCompressor(compression_params=zstandard.ZstdCompressionParameters.from_level(9,window_log=31,enable_ldm=True,threads=3)).stream_writer(f) as z, tarfile.open(fileobj=z,mode='w|') as t: t.add(src)
