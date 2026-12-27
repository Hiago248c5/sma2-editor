#include "defs.h"
#define run ((u32(*)(St*,u32,u32))0x030057B0)
static void push(St*t,u32 v){W[t->s--]=v;}static void push16(St*t,u32 v){push(t,v>>8);push(t,v);}
#define R8(a) (*(volatile u8*)(a))
#define R16(a) (*(volatile u16*)(a))
#define TILE R16(0x0300302C)
#define YPOS 0x0300444C
#define XPOS 0x03004450
static const u16*list(const Cfg*c){return (const u16*)c->levels[R16(0x03004420+0x8EE)];}
static void sound(u32 n){((void(*)(u32,void*))0x0809B5CD)(n,(void*)0x03002B68);}
// som e blocos trocados pelo ASM: passa para as rotinas do SMA2
static void finish(St*t){
  u32 i;if(W[0x1DF9])sound(W[0x1DF9]);if(W[0x1DFC])sound(W[0x1DFC]+0x32);W[0x1DF9]=W[0x1DFC]=0;
  if(!t->npend)return;
  const u16*l=list(t->cfg);u32 ys=*(u32*)YPOS,xs=*(u32*)XPOS,g=R8(0x0300408A),keep=TILE;
  for(i=0;i<t->npend;i++){
    u32 k=t->pend[i],h=W[0xC800+k]|W[0x1C800+k]<<8,s=h<0x200?h:0x25,xx,yy;const u16*q;
    if(l)for(q=l;*q!=0xFFFF;q+=3)if(q[1]==h){s=q[0];break;}
    if(R8(0x03004420+0x1E)&1){yy=k>>9<<8|(k&0xF0);xx=k&0x100|(k&15)<<4;}
    else{u32 n=0,r=k;while(r>=0x1B0){r-=0x1B0;n++;}yy=r&0x1F0;xx=n<<8|(r&15)<<4;}
    *(u16*)YPOS=yy;*(u16*)XPOS=xx;R8(0x0300408A)=2;((void(*)(void))0x0800E831)();
    k=(R16(YPOS)&0x1F0)|(R16(XPOS)>>4&15);
    (*(u8**)(0x03004420+0x1184))[k]=s;(*(u8**)(0x03004420+0x1188))[k]=s>>8;
    ((void(*)(u32))0x0800E255)(s);}
  t->npend=0;*(u32*)YPOS=ys;*(u32*)XPOS=xs;R8(0x0300408A)=g;TILE=keep;}
static void prep(St*t,const Cfg*c,u32 s){if(HD->going)s=HD->st.s-(c->sa1?0x3E08:8);t->cfg=c;t->map=c->map;t->rom=c->rom;t->size=c->size;t->sa1=c->sa1;t->s=c->sa1?0x3E00+s:s;t->d=0;t->p=F_M|F_X;t->a=t->x=t->y=0;t->npend=0;t->steps=6000;if(c->sa1)t->d=0x3000;W[0x100]=0x14;*(u16*)(W+0x10A)=0;W[0x10B]=R8(0x03004420+0x8EE);W[0x10C]=R8(0x03004420+0x8EF);}
static void load(const Cfg*c){if(*(u32*)0x030057B0!=c->code[0]){u32 i;for(i=0;i<c->len;i++)((u32*)0x030057B0)[i]=c->code[i];}}
// contato com bloco: sp = r4-r7 e lr de quem chamou 0806D1A4, depois a pilha dele
void block(u32*sp,const Cfg*c){
  load(c);
  u8 keep[sizeof(St)];const u16*l=list(c);u32 v=TILE,busy=EX->busy,lr=sp[4],code=0,pc,i;St*t=ST;
  if(!l)return;while(*l!=v){if(*l==0xFFFF)return;l+=3;}
  if(lr==0x0806D18D){lr=sp[9];if(lr==0x0806CF85)lr=sp[14];if(lr==0x0806BE1D)code=0x39;else if(lr==0x0806BF0F)code=0xB1;else if(lr==0x0806C057)code=0x26;else if(lr==0x0806C09D)code=0x3C;else if(lr==0x0806C161)code=0x8C;else if(lr==0x0806C411)code=0x4C;else if(lr==0x0806C5F3)code=0xEB;else if(lr==0x0806CDD3)code=0xEA;else if(lr==0x0806C201)code=0xC9;else if(lr==0x0806C48D)code=0x75;pc=0x00F4DD;}
  else if(lr==0x08031AFF||lr==0x08031BC7){lr=sp[7];if(lr!=0x08032B45&&lr!=0x08032BF9)return;code=R8(0x0300302C+0xECD)>=2?0x71:0x57;pc=0x019533;}
  else return;
  if(!code)return;
  if(busy)for(i=0;i<sizeof(St);i++)keep[i]=((u8*)t)[i];                             // contato dentro de uma rotina nativa que o próprio ASM chamou
  EX->busy=0;prep(t,c,0x1F0);if(busy)t->s=((St*)keep)->s-8;
  push(t,0xEC);push(t,code);push16(t,pc==0x00F4DD?0xF463:0x94B2);
  t->pc=pc;t->db=pc>>16;t->a=l[1]>>8;if(pc!=0x00F4DD)t->x=R8(0x0300302C+0xED5);
  TILE=l[1]&255;
  u32 ok=run(t,0x00F545,pc+4),r=(t->a&255)<<8|(TILE&255);
  TILE=v;finish(t);
  if(ok&&r!=l[2])TILE=r;
  if(busy){for(i=0;i<sizeof(St);i++)((u8*)t)[i]=keep[i];EX->busy=1;}}
#define SPR(i) ((u8*)0x030036F8+(i)*0x64)
// números que só existem no hack fariam o SMA2 saltar para fora das tabelas dele
static void clamp(u32 at,u32 step,u32 n,u32 max){for(;n--;at+=step)if(R8(at)>max)R8(at)=0;}
static u32 sub(const Cfg*c,St*t,u32 pc,u32 x){                                     // chama uma rotina do hack como JSR e espera ela voltar
  push16(t,0xFFEF);t->pc=pc;t->db=pc>>16;t->x=t->a=x;return run(t,(pc&0xFF0000)|0xFFF0,0xFF000000);}
static u32 far(const Cfg*c,St*t,u32 pc,u32 x){push(t,0);push16(t,0xFFEF);t->pc=pc;t->db=pc>>16;t->x=t->a=x;return run(t,0xFFF0,0xFF000000);}
// ponteiros que o SA-1 Pack deixa prontos para o sprite da vez
static void turn(St*t,const Cfg*c,u32 i,u32 id){prep(t,c,0x1F0);if(c->sa1){*(u16*)(W+0xB4)=0x3200+i;*(u16*)(W+0xCC)=0x3216+i;*(u16*)(W+0xEE)=0x322C+i;W[0x87]=id;}}
// um sprite: devolve 1 se o ASM do hack cuidou dele
u32 sprite(u8*s,const Cfg*c){
  u32 i=(s-SPR(0))/0x64,k;Ex*e=EX;St*t=ST;u32 extra=c->sa1?0x6040-0x6000:0x1AB10,num=c->sa1?0x6083-0x6000:0x1AB9E;
  if(!s[0x1C]){e->own[i]=0;return 0;}
  if(e->own[i]&&e->id[i]!=s[0x1A])e->own[i]=0;
  if(!e->own[i]){
    W[extra+i]=0;
    const u16*l=(const u16*)c->sprites[R16(0x03004420+0x8EE)];
    if(l&&s[0x1C]==1&&s[0x1A]==0x36)for(;*l!=0xFFFF;l+=5)if(l[0]==*(u16*)(s+0x10)&&l[1]==*(u16*)(s+0x12)){
      load(c);turn(t,c,i,0x36);W[num+i]=l[2];if(!far(c,t,0x07F7D2,i))return 0;
      turn(t,c,i,s[0x1A]);if(!far(c,t,0x0187A7,i))return 0;
      W[extra+i]=l[2]>>8;for(k=0;k<4;k++)W[(c->sa1?0x99+k*22:0x1AB40+k*12)+i]=((u8*)(l+3))[k];
      s[0x1C]=1;e->own[i]=1;break;}
    if(!e->own[i]){if(!(c->patched[s[0x1A]>>3]>>(s[0x1A]&7)&1))return 0;e->own[i]=2;}}
  load(c);turn(t,c,i,s[0x1A]);
  if(e->oam>0xEC)e->oam=0;
  k=0x15EA+i;if(c->sa1)k=0x33A2+i;W[k]=e->oam;
  R8(0x0300302C+0xED5)=i;
  if(!sub(c,t,0x018127,i)){s[0x1C]=0;s[0x39]=0xFF;e->own[i]=0;}                      // código que não dá para rodar: o sprite some em vez de travar o jogo
  finish(t);
  e->id[i]=s[0x1A];
  while(e->oam<0xF0&&W[0x301+e->oam]!=0xF0)e->oam+=4;
  for(k=0;k<12;k++)if(!e->own[k]&&SPR(k)[0x1C]&&W[extra+k]&8){e->own[k]=1;e->id[k]=SPR(k)[0x1A];}       // sprites que este criou
  clamp(0x0300331C+0xC,0x10,4,5);clamp(0x03003034+0x24,0x30,4,7);clamp(0x0300351C+0x18,0x1C,12,11);
  return 1;}
// linhas desenhadas desde que este quadro do jogo começou
static u32 lines(void){u32 v=R16(0x04000006)&255;return v>=160?v-160:v+68;}
// at = desvio no SMW, stop = onde ele volta se não voltar para perto (sem tabela: este código não pode ter dados fora dele).
// until = linha em que ele para e fica para o quadro seguinte (0 = vai até o fim); devolve 1 quando acabou
static u32 hook(const Cfg*c,u32 k,u32 at,u32 stop,u32 until){
  Ex*e=EX;St*t=ST;Held*h=HD;u32 i,ok;if(!(c->hooks>>k&1)||e->late[k]>2)return 1;
  load(c);
  if(h->going){for(i=0;i<sizeof(St);i++)((u8*)t)[i]=((u8*)&h->st)[i];for(i=0;i<16;i++)W[i]=h->low[i];h->going=0;}
  else{prep(t,c,0x1F0);t->pc=at;t->db=0;if(k==4)t->a=R8(0x03002C08);h->total=0;}
  for(;;){
    t->steps=6;ok=run(t,stop,at+4);if(ok)break;
    if(t->steps||++h->total>10000){e->late[k]++;break;}                         // laço que espera um aparelho do SNES: desiste depois de três vezes
    if(until&&lines()>until){finish(t);for(i=0;i<sizeof(St);i++)((u8*)&h->st)[i]=((u8*)t)[i];for(i=0;i<16;i++)h->low[i]=W[i];h->going=1;return 0;}}
  finish(t);return 1;}
// extras: projéteis e grupos de sprites criados pelo ASM vivem só na memória dele
static void others(const Cfg*c){
  u32 i;St*t=ST;
  for(i=0;i<20;i++)if(W[0x1892+i]){load(c);prep(t,c,0x1F0);W[0x15E9]=i;t->pc=0x02F815;t->db=2;t->x=i;if(!run(t,0x02F81D,0xFF000000))W[0x1892+i]=0;finish(t);}
  if(W[0x18B9]){load(c);prep(t,c,0x1F0);if(!sub(c,t,0x02AFFE,0))W[0x18B9]=0;finish(t);}
  for(i=0;i<10;i++)if(W[0x170B+i]){load(c);prep(t,c,0x1F0);R8(0x0300302C+0xED5)=i;if(!sub(c,t,0x029B16,i))W[0x170B+i]=0;finish(t);}}
// o hack mudou a rotina de dano ou de morte do Mario: roda a dele e devolve 1 se ela não machucou; se machucou, quem mostra é a do SMA2
static u32 harm(const Cfg*c,u32 bit,u32 pc){
  u8 keep[sizeof(St)];St*t=ST;u32 i,busy=EX->busy,state=R8(0x03003FA0),power=R8(0x030043A8),up=R8(0x03003FAD),wait=R16(0x0300402C),ok;
  if(!(c->hooks&bit)||bit==64&&state)return 0;
  load(c);if(busy)for(i=0;i<sizeof(St);i++)keep[i]=((u8*)t)[i];
  EX->busy=0;prep(t,c,0x1F0);if(busy)t->s=((St*)keep)->s-8;
  ok=far(c,t,pc,0);
  if(!ok||R8(0x03003FA0)!=state){ok=0;R8(0x03003FA0)=state;R8(0x030043A8)=power;R8(0x03003FAD)=up;R16(0x0300402C)=wait;W[0x1DF9]=0;}
  W[0x1DFB]=0;finish(t);if(busy){for(i=0;i<sizeof(St);i++)((u8*)t)[i]=keep[i];EX->busy=1;}
  return ok;}
u32 hurt(const Cfg*c){return harm(c,64,0x00F5B7);}
u32 kill(const Cfg*c){return R8(0x03003FA0)==9?0:harm(c,128,0x00F60A);}
// passa o OAM do SNES para o formato do GBA; k = lista da vez
static void one(u8*q,u32 b,u32 k){
    Held*h=HD;u32 y=q[1],n,x=q[0]|(b&1)<<8;if(y>=160&&y<0xF1||x>=240&&x<0x1F1||h->n[k]>127)return;u16*o=h->oam[k][h->n[k]++];
    n=q[2]|(q[3]&1)<<8;n=(n&~0x30)|(n&0x10)<<1|(n&0x20)>>1;
    u32 p=q[3]>>4&3;p=p>1?4-p:3;
    o[0]=y;o[1]=x|(q[3]>>6)<<12|(b&2?0x4000:0);o[2]=n|p<<10|(q[3]>>1&7)<<12;}
// filas de desenho do MaxTile (SA-1 Pack): quatro, cada uma crescendo para baixo
static void queue(u32 k,u32 l,u32 show){
  u16*p=(u16*)(W+0x180+k*16);u32 top=0xB9FC+k*0x200,aux=0xB67F+k*0x80,i;
  if(show)for(i=p[0]+4;i<=top&&i>top-0x200;i+=4)one(W+i,W[aux-(top-i)/4],l);
  p[0]=p[2]=top;p[1]=p[3]=aux;p[4]=top-0x200;p[5]=aux-0x80;}
static void collect(const Cfg*c,u32 l){
  u32 i,max=c->hooks&32;if(max)queue(0,l,1);
  for(i=0;i<128;i++){u8*q=W+0x200+i*4;if(q[1]!=0xF0){one(q,W[0x420+i],l);q[1]=0xF0;W[0x420+i]=0;}}
  if(max)for(i=1;i<4;i++)queue(i,l,1);}
// põe uma lista nos lugares livres do OAM do GBA
static u32 put(u32 l,u32 i,u32 j){
  u16*o=(u16*)0x03002C28;for(;i<HD->n[l];i++){while(j<128&&(o[j*4]&255)!=0xA0)j++;if(j==128)break;u16*q=HD->oam[l][i];o[j*4]=q[0];o[j*4+1]=q[1];o[j*4+2]=q[2];j++;}return j;}
// uma volta do código por fase são três desvios: dois antes do quadro do jogo e um depois
static void rounds(const Cfg*c,u32 after,u32 until){
  Held*h=HD;
  if(!(c->hooks&28))return;
  while(h->stage<2||after||h->going){
    if(h->stage==0){if(!hook(c,2,0x009322,0x00A1DA,until))break;h->stage=1;}
    else if(h->stage==1){if(!hook(c,3,0x00A242,0xFFFFFFFF,until))break;h->stage=2;}
    else{if(!hook(c,4,0x00A2EE,0x008494,until))break;h->stage=0;collect(c,h->show^1);h->show^=1;h->n[h->show^1]=0;break;}}}
// fila de textos e desenhos ($7F837B): no SMW o quadro seguinte a desenha e esvazia; aqui só esvazia, senão ela cresce por cima do resto da memória
static void drain(void){W[0x1837B]=W[0x1837C]=0;W[0x1837D]=0xFF;}
void frame(const Cfg*c){
  Held*h=HD;u32 a,was;
  a=h->native;rounds(c,0,a<175?185-a:10);
  if(h->mixed)collect(c,h->show^1);                                          // separa o que é do código por fase antes de os sprites desenharem
  h->frames++;a=lines();was=EX->used;EX->oam=0;((void(*)(void))c->play)();others(c);h->mixed=EX->used!=was;
  // os sprites usam o fim da lista em curso só neste quadro
  u32 l=h->show^1,n=h->n[l];if(h->mixed)collect(c,l);
  put(l,n,put(h->show,0,0));h->n[l]=n;h->native=lines()-a&255;
  rounds(c,1,185);if(!h->going)drain();}
void start(const Cfg*c){
  u32 i;Ex*e=EX;for(i=0x13D3;i<0x1BA2;i++)if(!c->map[i])W[i]=0;
  for(i=0x201;i<0x400;i+=4)W[i]=0xF0;for(i=0;i<128;i++)W[0x420+i]=0;for(i=0;i<sizeof(Ex);i++)((u8*)e)[i]=0;
  for(i=0;i<sizeof(Held);i++)((u8*)HD)[i]=0;W[0x64]=0x20;drain();if(c->hooks&32)for(i=0;i<4;i++)queue(i,0,0);hook(c,0,0x05808C,0x0583AC,0);
  // blocos condicionais do Lunar Magic: sinal, lugar no mapa, bloco, quantidade; o quadro 22 ainda vai desenhar o mapa
  const u16*l=(const u16*)c->conds[R16(0x03004420+0x8EE)];
  if(l)for(;*l!=0xFFFF;l+=4)if(W[0x1C060+(l[0]>>3)]>>(l[0]&7)&1)for(i=0;i<l[3];i++){((u8*)0x02002800)[l[1]+i]=l[2];((u8*)0x02006000)[l[1]+i]=l[2]>>8;}
  ((void(*)(void))c->load)();hook(c,1,0x00A5EE,0x00919B,0);}
