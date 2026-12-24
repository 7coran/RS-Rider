# Drama 3 on a 48 GB card: 36 GB of weights, little of anything else. On 80 GB leave all the options out.
# In sglang_omni/models/fishaudio_drama3/engine_builder.py set cuda_graph_backend_prefill to CudaGraphBackend.DISABLED first: its graphs don't fit.
. /w/vd/bin/activate; cd /w; export PYTORCH_CUDA_ALLOC_CONF=expandable_segments:True
exec sgl-omni serve --model-path /w/m/drama --port 8000 --host 127.0.0.1 --tts_engine.gpu_memory_fraction 0.88 --vocoder.gpu_memory_fraction 0.045 --preprocessing.total_reserve_bytes 2560MiB \
  --tts_engine.factory.context_length 2048 --tts_engine.factory.max_running_requests 16 --tts_engine.engine.max_total_tokens 14000 --tts_engine.factory.max_new_tokens 700 \
  --tts_engine.factory.gdn_prefill_cuda_graphs false --tts_engine.factory.first_frame_cuda_graphs false --vocoder.factory.window_cuda_graphs false --preprocessing.factory.reference_encode_graph_max_seconds 0
