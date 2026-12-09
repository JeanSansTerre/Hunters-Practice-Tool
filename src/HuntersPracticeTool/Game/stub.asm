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
    jmp flycode

times 0x700-($-$$) db 0
; No clip flying, once per frame on the game thread. Data: +0x9C0 u32 on, +0x9C4 float up speed (m/s, <0 = down),
; +0x9C8 float walk boost (extra multiple of the game's own movement), +0x9CC float 1.0, +0x9D0 vec4 last position,
; +0x9E0 u32 last valid, +0x9E8 address of the WorldChrMan pointer, +0x9F0 mask {-1,0,-1,0} (x and z only).
; Player physics = [[[[WorldChrMan]+0x60]+0x3B0]+0x68]; position +0x1E0/+0x1F0, warp flags +0x210/+0x32A as the
; game's own set-position (BN 0x1CC16A0). Frame time = flipper +0x264.
flycode:
    mov edx, [rel $$+0x9C0]
    or edx, [rel $$+0x9E4]
    jz .off
    mov rax, [rel $$+0x9E8]
    test rax, rax
    jz .off
    mov rax, [rax]
    test rax, rax
    jz .off
    mov rax, [rax+0x60]
    test rax, rax
    jz .off
    mov rax, [rax+0x3B0]
    test rax, rax
    jz .off
    mov rax, [rax+0x68]
    test rax, rax
    jz .off
    ; No fall damage: the fall height (env 51, BN 0x1E14119) is [phys+0x2B4] - y; keep the start at the current y.
    mov edx, [rax+0x1E4]
    mov [rax+0x2B4], edx
    cmp dword [rel $$+0x9C0], 0
    je .off
    mov rcx, [rel $$+0x2D8]
    test rcx, rcx
    jz .off
    mov rcx, [rcx]
    test rcx, rcx
    jz .off
    vmovss xmm2, [rcx+0x264]
    vmovups xmm0, [rax+0x1E0]
    xor r8d, r8d
    cmp dword [rel $$+0x9E0], 0
    je .vert
    vmovss xmm3, [rel $$+0x9C8]
    vxorps xmm4, xmm4, xmm4
    vcomiss xmm3, xmm4
    jbe .vert
    vsubps xmm1, xmm0, [rel $$+0x9D0]
    vandps xmm1, xmm1, [rel $$+0x9F0]
    vdpps xmm4, xmm1, xmm1, 0xF1
    vcomiss xmm4, [rel $$+0x9CC]
    jae .vert
    vxorps xmm5, xmm5, xmm5
    vcomiss xmm4, xmm5
    jbe .vert
    vbroadcastss xmm3, [rel $$+0x9C8]
    vmulps xmm1, xmm1, xmm3
    vaddps xmm0, xmm0, xmm1
    mov r8d, 1
.vert:
    vmovss xmm3, [rel $$+0x9C4]
    vxorps xmm4, xmm4, xmm4
    vucomiss xmm3, xmm4
    je .write
    vmulss xmm3, xmm3, xmm2
    vinsertps xmm4, xmm4, xmm3, 0x10
    vaddps xmm0, xmm0, xmm4
    mov r8d, 1
.write:
    test r8d, r8d
    jz .keep
    vmovups [rax+0x1E0], xmm0
    vmovups [rax+0x1F0], xmm0
    mov word [rax+0x210], 0x101
    mov byte [rax+0x32A], 1
.keep:
    vmovups [rel $$+0x9D0], xmm0
    mov dword [rel $$+0x9E0], 1
    ret
.off:
    mov dword [rel $$+0x9E0], 0
    ret
