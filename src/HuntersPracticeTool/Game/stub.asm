bits 64
default rel
org 0
    push rdi
    call [rel $$+0x120]
    pop rdi
    inc qword [rel $$+0x138]
    cmp qword [rel $$+0x100], 0
    je .warp
    push rbx
    sub rsp, 0x10
    mov qword [rsp], 0
    mov rdi, [rel $$+0x108]
    mov esi, [rel $$+0x110]
    mov edx, [rel $$+0x114]
    mov ecx, [rel $$+0x118]
    mov r8d, 1
    mov r9d, 1
    call [rel $$+0x128]
    mov [rel $$+0x130], rax
    add rsp, 0x10
    pop rbx
    mov qword [rel $$+0x100], 0
.warp:
    cmp qword [rel $$+0x140], 0
    je .gem
    sub rsp, 8
    mov rdi, [rel $$+0x148]
    lea rsi, [rel $$+0x180]
    lea rdx, [rel $$+0x190]
    lea rcx, [rel $$+0x1A0]
    call [rel $$+0x168]
    add rsp, 8
    mov qword [rel $$+0x140], 0
.gem:
    jmp gemcode
.done:
    ret

times 0x400-($-$$) db 0
gemcode:
    cmp qword [rel $$+0x1B0], 0
    je .gdone
    push rbx
    sub rsp, 0x10
    mov qword [rel $$+0x1C0], 0
    lea rdi, [rel $$+0x1C0]
    mov rsi, [rel $$+0x1B8]
    lea rdx, [rel $$+0x200]
    call [rel $$+0x1C8]
    mov qword [rsp], 0
    mov rdi, [rel $$+0x108]
    xor esi, esi
    lea rdx, [rel $$+0x1C0]
    mov ecx, 1
    xor r8d, r8d
    mov r9d, 1
    call [rel $$+0x1D0]
    mov [rel $$+0x1E0], rax
    lea rdi, [rel $$+0x1C0]
    call [rel $$+0x1D8]
    add rsp, 0x10
    pop rbx
    mov qword [rel $$+0x1B0], 0
.gdone:
    jmp callcode

times 0x500-($-$$) db 0
callcode:
    cmp qword [rel $$+0x2A0], 0
    je .cdone
    sub rsp, 8
    mov rdi, [rel $$+0x2B0]
    mov rsi, [rel $$+0x2B8]
    mov rdx, [rel $$+0x2C0]
    call [rel $$+0x2A8]
    mov [rel $$+0x2C8], rax
    add rsp, 8
    mov qword [rel $$+0x2A0], 0
.cdone:
    jmp speedcode

times 0x600-($-$$) db 0
; Game speed: scales the frame time the pacer just computed (flipper +0x264), before the game and LanternEngine
; read it. [$$+0x2D0] float factor (0 = off), [$$+0x2D8] address of the flipper pointer (image 0x55404F8).
speedcode:
    mov eax, [rel $$+0x2D0]
    test eax, eax
    jz .sdone
    mov rax, [rel $$+0x2D8]
    test rax, rax
    jz .sdone
    mov rax, [rax]
    test rax, rax
    jz .sdone
    vmovss xmm0, [rax+0x264]
    vmulss xmm0, xmm0, [rel $$+0x2D0]
    vmovss [rax+0x264], xmm0
.sdone:
    ret
