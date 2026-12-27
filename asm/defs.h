typedef unsigned char u8;typedef unsigned short u16;typedef unsigned int u32;typedef signed char s8;typedef short s16;
#define W ((u8*)0x02016000)            // bancos 7E e 7F
#define IW 0x03000000u
typedef struct {const u32*code;u32 len;const u16*map;const u8*rom;u32 size,sa1;const u32*levels;const u16*special;const u32*sprites;const u8*patched;u32 load,play,hooks;const u32*conds;} Cfg;
typedef struct {const Cfg*cfg;u32 a,x,y,s,d,db,pc,p,steps;const u16*map;const u8*rom;u32 size,npend;u8 sa1,mul[2],dummy[5];u16 div,quo,rem,pend[64];} St;
#define ST ((St*)0x03007800)            // na memória rápida, logo depois do processador
#define F_N 128
#define F_V 64
#define F_M 32
#define F_X 16
#define F_D 8
#define F_I 4
#define F_Z 2
#define F_C 1
// o que o ASM precisa lembrar entre um quadro e outro
typedef struct {u8 own[12],id[12],late[8];u32 oam,used,busy;} Ex;
#define EX ((Ex*)0x02036800)
// código por fase que não coube em um quadro: continua no seguinte; show = desenhos da última volta completa, os outros são os da volta em curso
typedef struct {St st;u8 low[16];u32 stage,going,total,native,show,n[2],frames,mixed;u16 oam[2][128][3];} Held;
#define HD ((Held*)0x02036000)
