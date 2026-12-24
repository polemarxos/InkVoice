# Makes InkVoice/card.onnx from language_model_fp16.onnx (Chatterbox Multilingual, onnx-community):
#   python card-model.py language_model_fp16.onnx card.onnx
# DirectML can't run the attention of the original (packed q, k, v, turned inside the operator) and its RotaryEmbedding is not
# exact, so attention is written out in plain operators. All sizes are fixed ("rows" when the app opens it: two for every line
# that is spoken at the same time): a card prepares itself anew for every new size.
# The weights stay in language_model_fp16.onnx_data.
import sys,numpy as np,onnx
from onnx import helper as h,TensorProto as T,numpy_helper as nh
SRC,OUT=sys.argv[1:3]; MAX,F=768,T.FLOAT16
m=onnx.load(SRC,load_external_data=False); g=m.graph; keep=[]
for n in g.node:
    if n.name.startswith(('/model/attn_mask_reformat','/model/constant')): continue
    if n.op_type!='GroupQueryAttention': keep.append(n); continue
    P=f"/L{n.input[3].split('.')[1]}/"
    def N(op,i,o,**a): keep.append(h.make_node(op,i,o,P+op+o[0].split('/')[-1],**a))
    N('Split',[n.input[0],'three'],[P+'q',P+'k',P+'v'],axis=2)
    for x in 'qkv': N('Reshape',[P+x,'heads'],[P+x+'h'])
    for x in 'qk':  # turn by the angles of this position
        N('Split',[P+x+'h','halves'],[P+x+'a',P+x+'b'],axis=3)
        N('Mul',[P+x+'a','cos'],[P+x+'ac']); N('Mul',[P+x+'b','sin'],[P+x+'bs']); N('Mul',[P+x+'b','cos'],[P+x+'bc']); N('Mul',[P+x+'a','sin'],[P+x+'as'])
        N('Sub',[P+x+'ac',P+x+'bs'],[P+x+'l']); N('Add',[P+x+'bc',P+x+'as'],[P+x+'r']); N('Concat',[P+x+'l',P+x+'r'],[P+x+'t'],axis=3)
    N('Where',['hot',P+'kt',n.input[3]],[n.output[1]]); N('Where',['hot',P+'vh',n.input[4]],[n.output[2]])
    N('Transpose',[n.output[1]],[P+'kk'],perm=[0,1,3,2]); N('Mul',[P+'qt','scale'],[P+'qs']); N('MatMul',[P+'qs',P+'kk'],[P+'s0'])
    N('Add',[P+'s0','mask'],[P+'s1']); N('Softmax',[P+'s1'],[P+'s2'],axis=-1); N('MatMul',[P+'s2',n.output[2]],[P+'o']); N('Reshape',[P+'o','flat'],[n.output[0]])
used={i for n in keep for i in n.input}
ini=[i for i in g.initializer if i.name in used]+[nh.from_array(np.array(v,t),k) for k,v,t in (('three',[1024]*3,'i8'),('halves',[32,32],'i8'),('heads',[-1,16,1,64],'i8'),('flat',[-1,1,1024],'i8'),('scale',.125,'f2'))]
kv=[i.name for i in g.input if i.name.startswith('past')]; vi=h.make_tensor_value_info
inp=[vi('inputs_embeds',T.FLOAT,['rows',1,1024]),vi('cos',F,['rows',1,1,32]),vi('sin',F,['rows',1,1,32]),vi('hot',T.BOOL,['rows',1,MAX,1]),vi('mask',F,['rows',1,1,MAX])]+[vi(k,F,['rows',16,MAX,64]) for k in kv]
out=[vi('logits',T.FLOAT,['rows',1,8194])]+[vi(k.replace('past_key_values','present'),F,['rows',16,MAX,64]) for k in kv]
for a,b in ((g.node,keep),(g.initializer,ini),(g.input,inp),(g.output,out)): del a[:]; a.extend(b)
del g.value_info[:]; onnx.save(m,OUT)
