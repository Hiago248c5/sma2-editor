#!/bin/sh
# Compila o processador 65816 (precisa do devkitARM) e põe o resultado em src/SnesCode.cs. Uso, na pasta asm: sh montar.sh
set -e; B=${DEVKITARM:-/c/devkitPro/devkitARM}/bin/arm-none-eabi; T=$(mktemp -d); PY=${PYTHON:-python}
F="-mcpu=arm7tdmi -mthumb-interwork -ffreestanding -fno-builtin -fno-strict-aliasing -w -nostdlib -I$T"
"$PY" gen.py > "$T/ops.h"; :
$B-gcc -marm -O2 $F -T link.ld -o "$T/cpu.elf" head.S cpu.c -lgcc; $B-objcopy -O binary "$T/cpu.elf" "$T/cpu.bin"; [ $(wc -c < "$T/cpu.bin") -le 8272 ] || { echo "o processador passou do lugar livre na memória rápida"; exit 1; }
$B-gcc -mthumb -Os $F -Wl,-Ttext=0 -Wl,-e,0 -o "$T/glue.elf" glue.c -lgcc; if $B-objdump -h "$T/glue.elf" | grep -q rodata; then echo "glue.c não pode ter tabelas constantes"; exit 1; fi; $B-objcopy -O binary -j .text "$T/glue.elf" "$T/glue.bin"
$B-gcc -mthumb -mcpu=arm7tdmi -c -o "$T/stub.o" stub.S; $B-objcopy -O binary -j .text "$T/stub.o" "$T/stub.bin"
$B-nm "$T/glue.elf" | grep -E " T (block|sprite|frame|start|hurt|kill)$" > "$T/glue.sym"; $B-nm "$T/stub.o" | grep -E " t (block|sprite|frame|start|hurt|kill)_stub$" > "$T/stub.sym"
"$PY" embutir.py "$T"; rm -r "$T"
