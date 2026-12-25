# Makes the fast form of VoxCPM2 for a graphics card, out of danyalmalik/VoxCPM2-ONNX-WebGPU:
#   python card-model.py <folder with the .onnx files> <folder for the three files> half   (card-*, for graphics cards)
#   python card-model.py <folder with the .onnx files> <folder for the three files> mixed  (mixed-words, for cards that are not exact enough)
#   python card-model.py <folder with the .onnx files> <folder for the three files> full   (cpu-*, for the processor)
# Both work on several lines at once. card-sound finds the next patch of sound (local diffusion, 6 rounds),
# card-patch turns it into a word for the language part, and card-words reads that word or up to
# "take" positions of text or sample for the lines that are being prepared. All sizes are fixed ("lines" and "take" are set when the app
# opens the file), because a card prepares itself anew for every new size. The weights stay in the original files.
import sys,math,mmap,hashlib,numpy as np,onnx,onnxruntime as ort
from onnx import helper as h,TensorProto as T,numpy_helper as nh
SRC,OUT=sys.argv[1].rstrip('/')+'/',sys.argv[2]; ROOM,STEPS=512,int(sys.argv[4]) if len(sys.argv)>4 else 7; F=T.FLOAT
HALF=len(sys.argv)>3 and sys.argv[3] in('half','mixed'); MIXED=len(sys.argv)>3 and sys.argv[3]=='mixed'; W=T.FLOAT16 if HALF else F
ini,nodes={},[]; cnt=[0]
def nm(p): cnt[0]+=1; return f"{p}_{cnt[0]}"
def N(op,ins,**a): o=nm(op); nodes.append(h.make_node(op,ins,[o],o,**a)); return o
def C(v,t='f4',full=False):
    if HALF and t=='f4' and not full: t='f2'
    v=np.array(v,t); k='c_'+t+'_'+'_'.join(str(x) for x in v.shape)+'_'+(hashlib.sha1(v.tobytes()).hexdigest()[:16]); ini.setdefault(k,nh.from_array(v,k)); return k
casts={}
def low(x):
    """to the precision of the calculations"""
    if not HALF: return x
    if x not in casts: casts[x]=N('Cast',[x],to=W)
    return casts[x]
def high(x): return N('Cast',[x],to=F) if HALF else x
class Src:
    def __init__(s,f):
        s.f=f+'.onnx'; m=onnx.load(SRC+s.f); s.t={i.name:i for i in m.graph.initializer}; s.q=[n for n in m.graph.node if n.op_type=='MatMulNBits']; s.h=open(SRC+s.f,'rb'); s.b=mmap.mmap(s.h.fileno(),0,access=mmap.ACCESS_READ); s.at=0; s.m=m
    def w(s,k): return low(s.raw(k)) if s.t[k].data_type==F else s.raw(k)
    def raw(s,k):
        o=s.f[:4]+'.'+k
        if o in ini: return o
        t=s.t[k]; raw=t.raw_data
        if len(raw)<256: ini[o]=nh.from_array(nh.to_array(t),o); return o
        p=s.b.find(raw[:128]); 
        while s.b[p:p+len(raw)]!=raw: p=s.b.find(raw[:128],p+1); assert p>0,k
        x=T(); x.name=o; x.data_type=t.data_type; x.dims.extend(t.dims); x.data_location=T.EXTERNAL
        for a,b in (('location',s.f),('offset',p),('length',len(raw))): e=x.external_data.add(); e.key=a; e.value=str(b)
        ini[o]=x; return o
    def lin(s,x,node,bias=None):
        o=nm('q'); a={k.name:k.i for k in node.attribute if k.name in('K','N','bits','block_size')}
        # mixed: the products that meet very large numbers next to very small ones are calculated in full precision
        k=[n.name for n in s.q].index(node.name)//7; full=MIXED and (s.f[:4] in('brid','resi') or 'down_proj' in node.name or k<3 or k>25)
        nodes.append(h.make_node('MatMulNBits',[high(x),s.raw(node.input[1]),s.raw(node.input[2])] if full else [x,s.w(node.input[1]),s.w(node.input[2])],[o],o,domain='com.microsoft',**a))
        if full: o=N('Cast',[o],to=W)
        return N('Add',[o,s.w(bias)]) if bias else o
    def named(s,part): r=[n for n in s.q if part in n.name]; assert len(r)==1,(part,[n.name for n in r]); return r[0]
def norm(x,w):
    # the squares do not fit in half precision
    x=high(x); v=N('ReduceMean',[N('Mul',[x,x]),C([-1],'i8')],keepdims=1); y=N('Div',[x,N('Sqrt',[N('Add',[v,C(1e-5,full=True)])])]); return N('Mul',[N('Cast',[y],to=W) if HALF else y,w])
def turn(x,cos,sin):
    o=[nm('h'),nm('h')]; nodes.append(h.make_node('Split',[x,C([64,64],'i8')],o,o[0],axis=3))
    return N('Add',[N('Mul',[x,cos]),N('Mul',[N('Concat',[N('Neg',[o[1]]),o[0]],axis=3),sin])])
def layers(x,s,qs,pre,dim,rope,cache=None):
    """qs: q k v o gate up down of every layer; dim: size of the hidden state"""
    for i in range(len(qs)//7):
        q,k,v,o,ga,up,dn=qs[7*i:7*i+7]
        for n,w in zip((q,k,v,o,ga,up,dn),('q_proj','k_proj','v_proj','o_proj','gate_proj','up_proj','down_proj')): assert w in n.name,(n.name,w)
        y=norm(x,s.w(f'{pre}layers.{i}.input_layernorm.weight'))
        Q,K,V=[N('Transpose',[N('Reshape',[s.lin(y,z),C([0,0,hd,128],'i8')])],perm=[0,2,1,3]) for z,hd in((q,16),(k,2 if cache else kvh(k)),(v,2 if cache else kvh(k)))]
        if rope: Q,K=turn(Q,*rope),turn(K,*rope)
        if cache:
            K=cache(i,'key',K); V=cache(i,'value',V)
        g=2 if cache else kvh(k)
        Q=N('Reshape',[N('Mul',[Q,C(128**-.5)]),C([0,g,-1,128],'i8')])
        S=N('MatMul',[Q,N('Transpose',[K],perm=[0,1,3,2])])
        if cache:
            S=N('Reshape',[S,C([0,16,-1,ROOM],'i8')]); S=N('Softmax',[N('Add',[S,low('mask')])],axis=-1); S=N('Reshape',[S,C([0,2,-1,ROOM],'i8')])
        else: S=N('Softmax',[S],axis=-1)
        A=N('Reshape',[N('MatMul',[S,V]),C([0,16,-1,128],'i8')])
        x=N('Add',[x,s.lin(N('Reshape',[N('Transpose',[A],perm=[0,2,1,3]),C([0,0,2048],'i8')]),o)])
        y=norm(x,s.w(f'{pre}layers.{i}.post_attention_layernorm.weight')); a=s.lin(y,ga)
        x=N('Add',[x,s.lin(N('Mul',[N('Mul',[a,N('Sigmoid',[a])]),s.lin(y,up)]),dn)])
    return norm(x,s.w(pre+'norm.weight'))
kvh=lambda n:[a.i for a in n.attribute if a.name=='N'][0]//128
fac=np.array(__import__('json').load(open(SRC+'config.json'))['lm_config']['rope_scaling']['short_factor'],'f4')
def angles(n):
    a=np.outer(np.arange(n,dtype='f4'),1/fac)*(1/10000**(np.arange(0,128,2,dtype='f4')/128)); a=np.concatenate([a,a],1); return np.cos(a).astype('f4'),np.sin(a).astype('f4')
dit,fe,lm,br,rl=[Src(x) for x in('dit_step_q4','feat_encoder_q4','base_lm_q4','bridge_q4','residual_lm_q4')]
small=lambda n:tuple(C(a[None,None]) for a in angles(n))
vi=h.make_tensor_value_info; n='lines'
def save(name,I,O):
    m=h.make_model(h.make_graph(nodes,'card',I,O,list(ini.values())),opset_imports=[h.make_opsetid('',21),h.make_opsetid('com.microsoft',1)],ir_version=10); onnx.save(m,OUT.rstrip('/')+'/'+(name.replace('card','mixed') if MIXED else name if HALF else name.replace('card','cpu'))); print(name,len(nodes)); nodes.clear(); ini.clear(); casts.clear()
# ---- the sound patch
P='m.feat_decoder.estimator.'; D=[n for n in dit.q if '/decoder/' in n.name or 'layers' in n.name]; ot=[n.name for n in dit.q if n not in D]; print(ot,len(D))
s=np.linspace(1,0,STEPS+1,dtype='f4'); ts=s+(np.cos(np.pi*s/2)-1+s)
def times():
    """the time tokens, once and for all"""
    a=dict(dit.t); out=[]; half=512; e=np.exp(np.arange(half,dtype='f4')*-(math.log(10000)/(half-1)))
    L1,L2,M1,M2=[dit.named(x) for x in('/time_mlp/linear_1','/time_mlp/linear_2','delta_time_mlp/linear_1','delta_time_mlp/linear_2')]
    nn=[]
    def go(x,l,b): nn.append(h.make_node('MatMulNBits',[x,l.input[1],l.input[2]],[l.name+'o'],domain='com.microsoft',**{k.name:k.i for k in l.attribute if k.name in('K','N','bits','block_size')})); nn.append(h.make_node('Add',[l.name+'o',b],[l.name+'p'])); return l.name+'p'
    def mlp(x,p,q,n):
        y=go(x,p,P+n+'.linear_1.bias'); nn.append(h.make_node('Sigmoid',[y],[y+'s'])); nn.append(h.make_node('Mul',[y,y+'s'],[y+'m'])); return go(y+'m',q,P+n+'.linear_2.bias')
    r=mlp('t',L1,L2,'time_mlp'); d=mlp('d',M1,M2,'delta_time_mlp'); nn.append(h.make_node('Add',[r,d],['o']))
    use={i for n in nn for i in n.input}; g=h.make_graph(nn,'t',[h.make_tensor_value_info('t',F,[None,1024]),h.make_tensor_value_info('d',F,[None,1024])],[h.make_tensor_value_info('o',F,[None,1024])],[v for k,v in a.items() if k in use])
    emb=lambda t:np.concatenate([np.sin(1000*t[:,None]*e),np.cos(1000*t[:,None]*e)],1).astype('f4'); t=ts[1:STEPS]
    return ort.InferenceSession(h.make_model(g,opset_imports=[h.make_opsetid('',21),h.make_opsetid('com.microsoft',1)],ir_version=10).SerializeToString()).run(None,{'t':emb(t),'d':emb(0*t)})[0]
TT=times()
both=lambda x:N('Concat',[x,x],axis=0)
mu=N('Concat',[dit.lin(low('lm_hidden'),dit.named('lm_to_dit'),'m.lm_to_dit_proj.bias'),dit.lin(low('residual_hidden'),dit.named('res_to_dit'),'m.res_to_dit_proj.bias')],axis=1)
pr=[n for n in dit.q if n not in D]; inp,cop,oup=[[n for n in pr if x in n.name and 'dit_proj' not in n.name][0] for x in('/in_proj','cond_proj','/out_proj')]
mu2=N('Concat',[mu,N('Mul',[mu,C(0.)])],axis=0); cond=both(dit.lin(low('before'),cop,P+'cond_proj.bias'))
zero=N('Mul',[N('Slice',[mu2,C([0],'i8'),C([1],'i8'),C([1],'i8')]),C(0.)])
y=N('Concat',[mu2,N('Add',[zero,N('Unsqueeze',[N('Gather',[C(TT),'step'],axis=0),C([1],'i8')])]),cond,both(dit.lin(low('noise'),inp,P+'in_proj.bias'))],axis=1)
y=layers(y,dit,D,P+'decoder.',1024,small(11)); y=N('Slice',[y,C([7],'i8'),C([11],'i8'),C([1],'i8')]); y=dit.lin(y,oup,P+'out_proj.bias')
o=[nm('v'),nm('v')]; nodes.append(h.make_node('Split',[y],o,o[0],axis=0,num_outputs=2)); a,b=[high(x) for x in o]
st=N('Div',[N('ReduceSum',[N('Mul',[a,b]),C([1,2],'i8')],keepdims=1),N('Add',[N('ReduceSum',[N('Mul',[b,b]),C([1,2],'i8')],keepdims=1),C(1e-8,full=True)])]); b=N('Mul',[b,st])
v=N('Add',[b,N('Mul',[N('Sub',[a,b]),'guide'])]); nodes.append(h.make_node('Sub',['noise',N('Mul',[v,N('Unsqueeze',[N('Gather',[C(np.array([[ts[k]-ts[k+1]] for k in range(1,STEPS)],'f4'),full=True),'step'],axis=0),C([1],'i8')])])],['patch']))
save('card-sound.onnx',[vi('noise',F,[n,4,64]),vi('before',F,[n,4,64]),vi('lm_hidden',F,[n,1,2048]),vi('residual_hidden',F,[n,1,2048]),vi('guide',F,[n,1,1]),vi('step',T.INT64,[1])],[vi('patch',F,[n,4,64])])
# ---- the patch as the next word
G='m.feat_encoder.'; E=[n for n in fe.q if 'layers' in n.name]; rest=[n for n in fe.q if n not in E]; print([n.name for n in rest],len(E))
y=fe.lin(low('patch'),[n for n in rest if 'in_proj' in n.name][0],G+'in_proj.bias'); st=C(nh.to_array(fe.t[G+'special_token']).reshape(1,1,1024)); y=N('Concat',[N('Add',[N('Mul',[N('Slice',[y,C([0],'i8'),C([1],'i8'),C([1],'i8')]),C(0.)]),st]),y],axis=1)
y=layers(y,fe,E,G+'encoder.',1024,small(5)); y=N('Slice',[y,C([0],'i8'),C([1],'i8'),C([1],'i8')]); nodes.append(h.make_node('Identity',[high(fe.lin(y,[n for n in rest if 'in_proj' not in n.name][0],'m.enc_to_lm_proj.bias'))],['word']))
save('card-patch.onnx',[vi('patch',F,[n,4,64])],[vi('word',F,[n,1,2048])])
# ---- the two language parts
words=N('Add',[low('given'),N('MatMul',[low('speaks'),low('word')])]); sound=low('sound')
kv=[]
def cache(pre):
    def f(i,what,new):
        p,o=f'past.{pre}{i}.{what}',f'present.{pre}{i}.{what}'; kv.append((p,o)); nodes.append(h.make_node('Where',['hot',N('MatMul',[low('write'),new]),p],[o],o)); return o
    return f
hid=layers(words,lm,lm.q,'lm.',2048,(low('cos'),low('sin')),cache('a'))
b={k:br.named(k) for k in ('in_proj','out_proj')}; oth=[n for n in br.q if n not in b.values()]; print([n.name for n in oth])
fq=br.lin(hid,b['in_proj'],'m.fsq_layer.in_proj.bias'); fq=N('Div',[N('Round',[N('Mul',[N('Tanh',[fq]),C(9.)])]),C(9.)]); fq=br.lin(fq,b['out_proj'],'m.fsq_layer.out_proj.bias')
lh=N('Add',[N('Mul',[fq,sound]),N('Mul',[hid,N('Sub',[C(1.),sound])])])
fus=[n for n in oth if 'fusion' in n.name][0]; sp=[n for n in oth if 'stop_proj' in n.name][0]; sh=[n for n in oth if 'stop_head' in n.name][0]
ri=br.lin(N('Concat',[lh,N('Mul',[words,sound])],axis=2),fus,'m.fusion_concat_proj.bias')
rh=layers(ri,rl,rl.q,'lm.',2048,None,cache('b'))
ln,rn=N('MatMul',[low('last'),lh]),N('MatMul',[low('last'),rh]); nodes+=[h.make_node('Identity',[high(ln)],['lm_next']),h.make_node('Identity',[high(rn)],['residual_next'])]
z=br.lin(ln,sp,'m.stop_proj.bias'); nodes.append(h.make_node('Identity',[high(br.lin(N('Mul',[z,N('Sigmoid',[z])]),sh))],['stop']))
save('card-words.onnx',[vi('given',F,[n,'take',2048]),vi('word',F,[n,1,2048]),vi('speaks',F,[n,'take',1]),vi('sound',F,[n,'take',1]),vi('last',F,[n,1,'take']),
   vi('cos',F,[n,1,'take',128]),vi('sin',F,[n,1,'take',128]),vi('mask',F,[n,1,'take',ROOM]),vi('write',F,[n,1,ROOM,'take']),vi('hot',T.BOOL,[n,1,ROOM,1])]+[vi(p,W,[n,2,ROOM,128]) for p,_ in kv],
   [vi('lm_next',F,[n,1,2048]),vi('residual_next',F,[n,1,2048]),vi('stop',F,[n,1,2])]+[vi(o,W,[n,2,ROOM,128]) for _,o in kv])
