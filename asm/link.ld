ENTRY(entry)
SECTIONS{ . = 0x030057B0; .text : { *(.head) *(.text*) *(.rodata*) *(.data*) *(.bss*) } /DISCARD/ : { *(.ARM*) *(.comment) *(.note*) } }
