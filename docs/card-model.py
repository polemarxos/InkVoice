# Makes InkVoice/card.onnx from language_model_fp16.onnx (Chatterbox Multilingual, onnx-community):
#   python card-model.py language_model_fp16.onnx card.onnx 1280
# A copy of the language part for graphics cards: same weights file, fixed sizes, one position at a time.
# DirectML's GroupQueryAttention takes separate q, k, v, turns nothing itself, and writes into the memory it is given.
import onnx,sys
from onnx import helper as h,TensorProto as T
SRC,OUT,MAX=sys.argv[1],sys.argv[2],int(sys.argv[3])
m=onnx.load(SRC,load_external_data=False); g=m.graph; keep=[]
for n in g.node:
    if n.name.startswith('/model/attn_mask_reformat') or n.name.startswith('/model/constant'): continue
    if n.op_type=='GroupQueryAttention':
        L=n.input[3].split('.')[1]; q=n.input[0]; p=f'/L{L}/'
        keep.append(h.make_node('Split',[q,'three'],[p+'q',p+'k',p+'v'],p+'split',axis=2))
        for x in 'qk': keep.append(h.make_node('RotaryEmbedding',[p+x,'position','cos_cache','sin_cache'],[p+x+'r'],p+'rot'+x,domain='com.microsoft',num_heads=16,interleaved=0))
        a=h.make_node('GroupQueryAttention',[p+'qr',p+'kr',p+'v',n.input[3],n.input[4],'filled','room'],list(n.output),n.name,domain='com.microsoft',num_heads=16,kv_num_heads=16,scale=0.125)
        keep.append(a); continue
    keep.append(n)
del g.node[:]; g.node.extend(keep)
g.initializer.extend([h.make_tensor('three',T.INT64,[3],[1024]*3),h.make_tensor('room',T.INT32,[1],[MAX])])
inp=[h.make_tensor_value_info('inputs_embeds',T.FLOAT,[2,1,1024]),h.make_tensor_value_info('position',T.INT64,[2,1]),h.make_tensor_value_info('filled',T.INT32,[2])]
kv=[i.name for i in g.input if i.name.startswith('past')]
inp+=[h.make_tensor_value_info(k,T.FLOAT16 if 'fp16' in SRC else T.FLOAT,[2,16,MAX,64]) for k in kv]
out=[h.make_tensor_value_info('logits',T.FLOAT,[2,1,8194])]+[h.make_tensor_value_info(k.replace('past_key_values','present'),T.FLOAT16 if 'fp16' in SRC else T.FLOAT,[2,16,MAX,64]) for k in kv]
del g.input[:],g.output[:],g.value_info[:]; g.input.extend(inp); g.output.extend(out)
onnx.save(m,OUT); print(len(g.node))
