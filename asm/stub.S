@ Desvios postos no código do SMA2; as constantes 11111111 e 2222222n o editor troca pelos endereços.
.thumb
.syntax unified
block_stub:                     @ no lugar das 4 primeiras instruções de 0806D1A4
push {r4-r7,lr}
mov r0,sp
ldr r1,cfg
ldr r2,blk
bl 1f
ldr r0,cur
ldr r1,[r0]
ldrh r0,[r1]
pop {r4-r7}
pop {r3}
mov lr,r3
ldr r3,back
lsrs r2,r0,#8
cmp r2,#0
bx r3
1: bx r2
.balign 4
cur: .word 0x03007A48
back: .word 0x0806D1AF
sprite_stub:                    @ no lugar das 4 primeiras instruções de 0802BB3C
push {r4,lr}
adds r4,r0,#0
ldr r1,cfg
ldr r2,spr
bl 1b
cmp r0,#0
bne 2f
adds r0,r4,#0
pop {r4}
pop {r1}
mov lr,r1
push {r4,r5,lr}
adds r4,r0,#0
ldrb r5,[r4,#0x1C]
cmp r5,#0
ldr r3,sprback
bx r3
2: pop {r4}
pop {r0}
bx r0
.balign 4
frame_stub:
push {lr}
ldr r0,cfg
ldr r2,frm
bl 1b
pop {r0}
bx r0
.balign 4
start_stub:
push {lr}
ldr r0,cfg
ldr r2,sta
bl 1b
pop {r0}
bx r0
.balign 4
hurt_stub:                      @ no lugar das 4 primeiras instruções de 0807081C
push {r4-r6,lr}
ldr r0,cfg
ldr r2,hur
bl 1b
cmp r0,#0
bne 3f
ldr r2,vars
movs r1,#0xE3
lsls r1,r1,#5
ldr r3,hurback
bx r3
.balign 4
kill_stub:                      @ no lugar das 3 primeiras instruções de 08070A14
push {r4-r5,lr}
ldr r0,cfg
ldr r2,kil
bl 1b
cmp r0,#0
bne 4f
movs r0,#0xC
ldr r2,music
bl 1b
ldr r3,kilback
bx r3
3: pop {r4-r6}
pop {r0}
bx r0
4: pop {r4-r5}
pop {r0}
bx r0
.balign 4
cfg: .word 0x11111111
blk: .word 0x22222220
spr: .word 0x22222221
frm: .word 0x22222222
sta: .word 0x22222223
hur: .word 0x22222224
kil: .word 0x22222225
vars: .word 0x03002340
music: .word 0x0809B348+1
hurback: .word 0x08070825
kilback: .word 0x08070A1D
sprback: .word 0x0802BB45
