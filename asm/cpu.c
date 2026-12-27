// Processador 65816 para o GBA: roda o ASM do hack de SNES e troca cada endereço do SMW pelo do SMA2.
#include "defs.h"
#include "ops.h"
#define PLAIN(p) ((u32)(p)-0x02000000<0x08000000)
#define NOIN __attribute__((noinline))
static u8 *low(St*t,u32 a){u32 e=t->map[a];if(!e)return W+a;return e&0x8000?(u8*)(0x0F000000|e&0x7FFF):(u8*)(IW+e);}
// endereço do SNES para o do GBA; 0 = registrador, 0E = mapa de blocos, 0F = caso especial da tabela
static u8 *NOIN memf(St*t,u32 a){
  u32 b=a>>16,o=a&0xFFFF,r;
  if(!(b&0x40)){
    if(o<0x2000)return low(t,o);
    if(o<0x8000){
      if(!t->sa1)return 0;
      if(o>=0x6000)return low(t,o-0x6000);
      if(o-0x3000<0x800){u32 e=t->map[o-0x1000];return e&0x8000?(u8*)(0x0F000000|e&0x7FFF):e?(u8*)(IW+e):W+(o<0x3100?o-0x3000:o);}
      if(o-0x3800<0x800)return W+o;                                               // pilha deste processador nos hacks com SA-1
      return 0;}
    r=(t->sa1&&b&0x80?b-0x40:b&0x7F)<<15|(o&0x7FFF);if(t->sa1==0&&t->size>0x400000&&b<0x80)r+=0x400000;}
  else if(b-0x7E<2||(t->sa1&&b-0x40<2)){
    if(o<0x2000&&!(b&1))return low(t,o);
    if(b>=0x7E&&o>=0xC800)return (u8*)0x0E000000;
    if(b==0x41&&o-0x8A00<0x80)return (u8*)0x03003E60+(o-0x8A00);                  // sprites da fase já carregados (no SA-1 a tabela sai de $1938)
    return W+((b&1)<<16|o);}
  else if(t->sa1)r=b>=0xC0?((b-0xC0)<<16|o)+(t->size>0x400000?0x400000:0):b<<15|(o&0x7FFF);
  else r=((b&0x7F)<<15|(o&0x7FFF))+(t->size>0x400000&&b<0x80?0x400000:0);
  return r<t->size?(u8*)t->rom+r:t->dummy;}
// o mesmo, com o caso mais comum (RAM baixa) na frente
static inline __attribute__((always_inline)) u8 *mem(St*t,u32 a){
  u32 o=a&0xFFFF;
  if(!(a&0x400000)&&o<0x8000){
    if(t->sa1){if(o-0x3000<0x800){u32 e=t->map[o-0x1000];if(e-1<0x7FFF)return (u8*)(IW+e);}else if(o>=0x6000)o-=0x6000;}
    if(o<0x2000){u32 e=t->map[o];if(!e)return W+o;if(e<0x8000)return (u8*)(IW+e);}}
  return memf(t,a);}
static u32 NOIN rdslow(St*t,u32 a,u8*p){
  if((u32)p>>24==0x0F){const u16*s=t->cfg->special+((u32)p&0x7FFF)*2;return s[1]?*(u8*)(IW+s[0]):*(int*)(IW+s[0])>>12&255;}
  if(p){                                                                          // mapa de blocos: volta ao número do hack
    u32 o=(a&0xFFFF)-0xC800,i,v;const u16*l;for(i=t->npend;i;i--)if(t->pend[i-1]==o)return W[a&0x1FFFF];     // troca ainda não aplicada
    v=((u8*)0x02002800)[o]|((u8*)0x02006000)[o]<<8;l=(const u16*)t->cfg->levels[*(u16*)(0x03004420+0x8EE)];
    if(l)for(;*l!=0xFFFF;l+=3)if(l[0]==v){v=l[1];break;}
    return a&0x10000?v>>8:v&255;}
  switch(a&0xFFFF){case 0x4214:return t->quo&255;case 0x4215:return t->quo>>8;case 0x4216:case 0x2306:return t->rem&255;case 0x4217:case 0x2307:return t->rem>>8;case 0x4212:return 0x80;}
  return 0;}
static u32 NOIN rd(St*t,u32 a){u8*p=mem(t,a);return PLAIN(p)?*p:rdslow(t,a,p);}
static u32 NOIN rd16(St*t,u32 a){u32 l=rd(t,a);return l|rd(t,a+1)<<8;}
static u32 NOIN rd24(St*t,u32 a){u32 l=rd16(t,a);return l|rd(t,a+2)<<16;}
static void NOIN wrslow(St*t,u32 a,u32 v,u8*p){
  if((u32)p>>24==0x0F){const u16*s=t->cfg->special+((u32)p&0x7FFF)*2;if(s[1])*(u8*)(IW+s[0])=*(u8*)(IW+s[1])=v;else*(int*)(IW+s[0])=(s8)v<<12;return;}   // velocidade em 16.16; posição guardada duas vezes
  if((u32)p>>24==0x0E){u32 i,o=a&0xFFFF,k=o-0xC800;for(i=0;i<t->npend;i++)if(t->pend[i]==k)break;
    if(i==t->npend&&i<64){u32 l=rd(t,0x7E0000|o),h=rd(t,0x7F0000|o);W[o]=l;W[0x10000|o]=h;t->pend[t->npend++]=k;}
    W[a&0x1FFFF]=v;return;}
  if(p)return;                                                                    // ROM
  switch(a&0xFFFF){
   case 0x4202:case 0x2251:t->mul[0]=v;break;case 0x2252:t->mul[1]=v;break;case 0x4203:t->rem=t->mul[0]*v;break;
   case 0x4204:t->div=(t->div&0xFF00)|v;break;case 0x4205:t->div=(t->div&255)|v<<8;break;
   case 0x4206:{u32 n=t->div,q=0,k;if(!v){t->quo=0xFFFF;t->rem=n;break;}for(k=16;k--;)if(n>=v<<k){n-=v<<k;q|=1<<k;}t->quo=q;t->rem=n;}break;
   case 0x2253:t->div=v;break;case 0x2254:t->rem=(u16)((t->mul[0]|t->mul[1]<<8)*(t->div|v<<8));break;}}
static void NOIN wr(St*t,u32 a,u32 v){u8*p=mem(t,a);v&=255;if((u32)p-0x02000000<0x02000000)*p=v;else wrslow(t,a,v,p);}
static void NOIN push(St*t,u32 v){u32 s=t->s;W[s]=v;t->s=(s-1)&0xFFFF;}
static u32 NOIN pull(St*t){u32 s=(t->s+1)&0xFFFF;t->s=s;return W[s];}
static void NOIN push16(St*t,u32 v){u32 s=t->s;W[s]=v>>8;W[s-1]=v;t->s=(s-2)&0xFFFF;}
static u32 NOIN pull16(St*t){u32 s=t->s;t->s=(s+2)&0xFFFF;return W[s+1]|W[s+2]<<8;}
// rotinas grandes que o SMA2 tem iguais: X = sprite; devolve 0 se não for uma delas, senão 2 + contato com o Mario
static u32 NOIN __attribute__((optimize("Os"))) native(u32 a,u32 x){
  u32 f=0,r,s=0x030036F8+x*0x64;
  switch(a){case 0x01801A:f=0x0802E8F5;break;case 0x018022:f=0x0802E8B5;break;case 0x01802A:f=0x0802E81D;break;case 0x018032:f=0x08034005;break;case 0x019138:f=0x08032729;break;case 0x01A7DC:f=0x080347FD;break;case 0x01803A:f=1;}
  if(!f||x>11)return 0;
  EX->busy=1;if(f==1){((u32(*)(u32))0x08034005)(s);f=0x080347FD;}r=((u32(*)(u32))f)(s);EX->busy=0;return 2|(r&255?1:0);}
#define UN __builtin_unreachable()
#define NZ(q,s) do{zf=nf=(q)<<(s);}while(0)
#define FLAGS() ((p&(F_V|F_M|F_X|F_D|F_I))|cy|(zf?0:F_Z)|(nf>>31?F_N:0))
#define SETP(q) do{p=(q);cy=p&1;zf=~p&F_Z;nf=p<<24;sm=p&F_M?24:16;sx=p&F_X?24:16;if(sx==24){x&=255;y&=255;}}while(0)
#define OFF ((u32)(c-hb))
#define GO(q) do{npc=(q);goto go;}while(0)
#define BR(q) do{if(q){c+=(s8)v;if((s8)v<0&&!n--)goto stuck;}goto next;}while(0)
#define SETA(q) do{v=(q);goto seta;}while(0)
#define WR(q,s) do{v=(q);v=v<<(s)>>(s);w=(s);goto store;}while(0)
// roda até um salto cair em stop1, voltar para perto do desvio (stop2 a stop2+5F) ou acabar o limite de saltos; devolve 1 se parou onde devia
u32 run(St*t,u32 stop1,u32 stop2){
  u32 a=t->a,x=t->x,y=t->y,p,n=t->steps,npc=t->pc,zf,nf,cy,sm,sx,bank,ea=0,v=0,w,op,mo;const u8*c,*hb;
  SETP(t->p);
go:
#ifdef TRACE
  {u32*q=(u32*)0x02037000;q[1+(q[0]++&0x1FFF)]=npc;}
#endif
  if(npc==stop1||npc-stop2<0x60){v=1;goto out;}
  if((npc&0x7EFFFF)==0xBEB0){((void(*)(void))0x0800E831)();npc=(pull16(t)+1)&0xFFFF;npc|=pull(t)<<16;goto go;}
  if(!n--){n=v=0;out:t->a=a;t->x=x;t->y=y;t->p=FLAGS();t->pc=npc;EX->used+=t->steps-n;t->steps=n;return v;stuck:npc=bank|((c-hb)&0xFFFF);n=0;goto go;}
  c=memf(t,npc);if(!PLAIN(c))return 0;hb=c-(npc&0xFFFF);bank=npc&0xFF0000;
next:
  op=c[0];mo=MODE[op];
  switch(mo&31){
   case 0:c+=1;goto run;
   case 1:v=c[1];c+=2;if(sm==16)v|=*c++<<8;goto run;
   case 2:v=c[1];c+=2;if(sx==16)v|=*c++<<8;goto run;
   case 3:case 4:v=c[1];c+=2;goto run;
   case 5:case 21:v=c[1]|c[2]<<8;c+=3;goto run;
   case 6:ea=(t->d+c[1])&0xFFFF;c+=2;break;
   case 7:ea=(t->d+c[1]+x)&0xFFFF;c+=2;break;
   case 8:ea=(t->d+c[1]+y)&0xFFFF;c+=2;break;
   case 9:ea=t->db<<16|rd16(t,(t->d+c[1])&0xFFFF);c+=2;break;
   case 10:ea=t->db<<16|rd16(t,(t->d+c[1]+x)&0xFFFF);c+=2;break;
   case 11:ea=(t->db<<16|rd16(t,(t->d+c[1])&0xFFFF))+y;c+=2;break;
   case 12:ea=rd24(t,(t->d+c[1])&0xFFFF);c+=2;break;
   case 13:ea=rd24(t,(t->d+c[1])&0xFFFF)+y;c+=2;break;
   case 14:ea=t->db<<16|c[1]|c[2]<<8;c+=3;break;
   case 15:ea=(t->db<<16|c[1]|c[2]<<8)+x;c+=3;break;
   case 16:ea=(t->db<<16|c[1]|c[2]<<8)+y;c+=3;break;
   case 17:ea=c[1]|c[2]<<8|c[3]<<16;c+=4;break;
   case 18:ea=(c[1]|c[2]<<8|c[3]<<16)+x;c+=4;break;
   case 19:ea=0x7E0000|(t->s+c[1])&0xFFFF;c+=2;                                    // pilha: sempre na memória própria
     if(mo&32){v=W[ea&0xFFFF];if(sm==16)v|=W[(ea&0xFFFF)+1]<<8;}else{W[ea&0xFFFF]=a;if(sm==16)W[(ea&0xFFFF)+1]=a>>8;goto next;}goto run;
   case 20:ea=(t->s+c[1])&0xFFFF;ea=(t->db<<16|W[ea]|W[ea+1]<<8)+y;c+=2;break;
   case 22:ea=bank|rd16(t,c[1]|c[2]<<8);c+=3;break;
   case 23:ea=c[1]|c[2]<<8;ea=bank|rd16(t,bank|((ea+x)&0xFFFF));c+=3;break;
   case 24:ea=rd24(t,c[1]|c[2]<<8);c+=3;break;
   default:UN;}
  if(mo&96)v=(mo&32?sm:sx)==16?rd16(t,ea):rd(t,ea);
run:
  switch(OPK[op]){
   case O_LDA:seta:if(sm==16)a=v&0xFFFF;else a=(a&0xFF00)|(v&255);NZ(v,sm);goto next;
   case O_LDX:x=v;NZ(x,sx);goto next;
   case O_LDY:y=v;NZ(y,sx);goto next;
   case O_STA:WR(a,sm);case O_STX:WR(x,sx);case O_STY:WR(y,sx);case O_STZ:WR(0,sm);
   case O_ORA:SETA(a|v);case O_AND:SETA(a&v);case O_EOR:SETA(a^v);
   case O_SBC:v=~v;v=v<<sm>>sm;
   case O_ADC:{u32 l=a<<sm>>sm,s;
     if(!(p&F_D))s=l+v+cy;
     else{u32 i,k=cy,z=0;for(i=0;i<32-sm;i+=4){u32 g=(l>>i&15)+(v>>i&15)+k;if(OPK[op]==O_ADC){k=g>9;if(k)g+=6;}else{k=g>15;if(!k)g-=6;}z|=(g&15)<<i;}s=z|k<<(32-sm);}
     cy=s>>(32-sm)&1;p&=~F_V;if((~(l^v)&(l^s))<<sm>>31)p|=F_V;SETA(s);}
   case O_CMP:w=a<<sm;v<<=sm;cy=w>=v;zf=nf=w-v;goto next;
   case O_CPX:w=x<<sx;v<<=sx;cy=w>=v;zf=nf=w-v;goto next;
   case O_CPY:w=y<<sx;v<<=sx;cy=w>=v;zf=nf=w-v;goto next;
   case O_BIT:zf=(a&v)<<sm;if((mo&31)!=1){nf=v<<sm;p&=~F_V;if(nf&0x40000000)p|=F_V;}goto next;
   case O_TSB:zf=(a&v)<<sm;WR(v|a,sm);
   case O_TRB:zf=(a&v)<<sm;WR(v&~a,sm);
   case O_INC:v++;NZ(v,sm);WR(v,sm);case O_DEC:v--;NZ(v,sm);WR(v,sm);
   case O_INCA:SETA(a+1);case O_DECA:SETA(a-1);
   case O_ASLA:v=a<<sm;cy=v>>31;SETA(v<<1>>sm);
   case O_ROLA:v=a<<sm;w=cy;cy=v>>31;SETA(v<<1>>sm|w);
   case O_LSRA:v=a<<sm>>sm;cy=v&1;SETA(v>>1);
   case O_RORA:v=a<<sm>>sm|cy<<(32-sm);cy=v&1;SETA(v>>1);
   case O_ASL:v<<=sm;cy=v>>31;v=v<<1>>sm;NZ(v,sm);WR(v,sm);
   case O_ROL:v<<=sm;w=cy;cy=v>>31;v=v<<1>>sm|w;NZ(v,sm);WR(v,sm);
   case O_LSR:cy=v&1;v>>=1;NZ(v,sm);WR(v,sm);
   case O_ROR:v|=cy<<(32-sm);cy=v&1;v>>=1;NZ(v,sm);WR(v,sm);
   case O_INX:x=(x+1)<<sx>>sx;NZ(x,sx);goto next;case O_INY:y=(y+1)<<sx>>sx;NZ(y,sx);goto next;case O_DEX:x=(x-1)<<sx>>sx;NZ(x,sx);goto next;case O_DEY:y=(y-1)<<sx>>sx;NZ(y,sx);goto next;
   case O_TAX:x=a<<sx>>sx;NZ(x,sx);goto next;case O_TAY:y=a<<sx>>sx;NZ(y,sx);goto next;case O_TXA:SETA(x);case O_TYA:SETA(y);
   case O_TXY:y=x;NZ(y,sx);goto next;case O_TYX:x=y;NZ(x,sx);goto next;case O_TSX:x=t->s<<sx>>sx;NZ(x,sx);goto next;case O_TXS:t->s=x;goto next;
   case O_TCD:t->d=a;NZ(a,16);goto next;case O_TDC:a=t->d;NZ(a,16);goto next;case O_TCS:t->s=a;goto next;case O_TSC:a=t->s;NZ(a,16);goto next;
   case O_XBA:a=(a>>8|a<<8)&0xFFFF;NZ(a,24);goto next;
   case O_PHA:v=a;w=sm;goto ph;case O_PHX:v=x;w=sx;goto ph;case O_PHY:v=y;w=sx;ph:if(w==16)push16(t,v);else push(t,v);goto next;
   case O_PLA:v=sm==16?pull16(t):pull(t);goto seta;case O_PLX:x=sx==16?pull16(t):pull(t);NZ(x,sx);goto next;case O_PLY:y=sx==16?pull16(t):pull(t);NZ(y,sx);goto next;
   case O_PHB:push(t,t->db);goto next;case O_PLB:t->db=pull(t);NZ(t->db,24);goto next;case O_PHK:push(t,bank>>16);goto next;
   case O_PHD:push16(t,t->d);goto next;case O_PLD:t->d=pull16(t);NZ(t->d,16);goto next;
   case O_PHP:push(t,FLAGS());goto next;case O_PLP:v=pull(t);SETP(v);goto next;
   case O_PEA:push16(t,v);goto next;case O_PER:push16(t,OFF+v);goto next;case O_PEI:push16(t,rd16(t,ea));goto next;
   case O_REP:v=FLAGS()&~v;SETP(v);goto next;case O_SEP:v|=FLAGS();SETP(v);goto next;
   case O_CLC:cy=0;goto next;case O_SEC:cy=1;goto next;case O_CLD:p&=~F_D;goto next;case O_SED:p|=F_D;goto next;case O_CLV:p&=~F_V;goto next;case O_CLI:case O_SEI:case O_NOP:case O_WDM:case O_XCE:case O_WAI:goto next;
   case O_BPL:BR((int)nf>=0);case O_BMI:BR((int)nf<0);case O_BVC:BR(!(p&F_V));case O_BVS:BR(p&F_V);
   case O_BCC:BR(!cy);case O_BCS:BR(cy);case O_BNE:BR(zf);case O_BEQ:BR(!zf);case O_BRA:BR(1);
   case O_BRL:GO(bank|((OFF+v)&0xFFFF));
   case O_JMP:GO(op==0x4C?bank|(ea&0xFFFF):ea);case O_JML:GO(ea);
   case O_JSR:push16(t,OFF-1);GO(bank|(ea&0xFFFF));
   case O_JSL:if((ea&0x7F0000)==0x10000){w=native(ea&0x7FFFFF,x);if(w){cy=w&1;goto next;}}push(t,bank>>16);push16(t,OFF-1);GO(ea);
   case O_RTS:GO(bank|((pull16(t)+1)&0xFFFF));
   case O_RTL:npc=(pull16(t)+1)&0xFFFF;npc|=pull(t)<<16;goto go;
   case O_RTI:v=pull(t);SETP(v);npc=pull16(t);npc|=pull(t)<<16;goto go;
   case O_MVN:case O_MVP:{u32 s=OPK[op]==O_MVN?1:-1;t->db=v&255;do{wr(t,(v&255)<<16|y,rd(t,(v>>8)<<16|x));x=(x+s)<<sx>>sx;y=(y+s)<<sx>>sx;a=(a-1)&0xFFFF;}while(a!=0xFFFF);}goto next;
   default:                                                                       // BRK: memória vazia, onde o SMW ou o SA-1 teriam uma rotina
     npc=bank|(OFF-(mo&31?2:1));w=npc&0xFFFF;
     if(npc==0x7F8000){for(v=0x201;v<0x400;v+=4)W[v]=0xF0;npc=(pull16(t)+1)&0xFFFF;npc|=pull(t)<<16;goto go;}
     if(t->sa1&&(w==0x1E80||w==0x1E85)){push(t,bank>>16);push16(t,0x1E8F);GO(rd24(t,w==0x1E80?0x3180:0x3183));}
     if(t->sa1&&w==0x1E90)GO(bank|((pull16(t)+1)&0xFFFF));
     t->pc=npc;return 0;}
store:
  wr(t,ea,v);if(w==16)wr(t,ea+1,v>>8);goto next;}
