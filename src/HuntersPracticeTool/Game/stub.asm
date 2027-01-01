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
    jmp floorcode
.off:
    mov dword [rel $$+0x9E0], 0
    ; No clip just went off: gravity and map collision back on, once. [$$+0xBE8] u32 = they were switched off.
    cmp dword [rel $$+0x9C0], 0
    jne .offdone
    cmp dword [rel $$+0xBE8], 0
    je .offdone
    mov dword [rel $$+0xBE8], 0
    mov rax, [rel $$+0x9E8]
    mov rax, [rax]
    test rax, rax
    jz .offdone
    mov rax, [rax+0x60]
    test rax, rax
    jz .offdone
    and byte [rax+0x1E1], 0xBF
    mov rax, [rax+0x58]
    test rax, rax
    jz .offdone
    and word [rax+0x114], 0xFFEF
.offdone:
    ret

times 0xC00-($-$$) db 0
; No clip area update, every 8th frame while flying. The game picks the area to load and show from the floor part
; (HitIns) under the character, chr +0x288, and only changes it on ground contact (image 0x18BECF0). While there is
; no contact, look up the floor below with the game's own cast and set it with the game's own function.
; Data: +0xB80 u32 countdown, +0xB84 u32 changes made, +0xB88 cast fn (image 0x1809600), +0xB90 set floor fn (image
; 0x18BBA70), +0xB98 address of the physics pointer (image 0x553D700), +0xBA0 from, +0xBB0 ray {0,-300,0,0},
; +0xBC0 hit position, +0xBD0 u32 shape key, +0xBD4 float fraction, +0xBD8 cast radius, +0xBDC 0.5, +0xBE0 0.6.
floorcode:
    ; First, every frame: no gravity (chr +0x1E1 bit 0x40) and no map collision ([chr+0x58]+0x114 bit 0x10) together,
    ; here because the game rewrites the whole flag word, so a write from outside can get lost and the character falls
    ; through the floor. After a load, only once the character has stood on the ground (bit 0x80, image 0x18BF335).
    mov rax, [rel $$+0x9E8]
    mov rax, [rax]
    test rax, rax
    jz .ret
    mov rax, [rax+0x60]
    test rax, rax
    jz .ret
    test byte [rax+0x1E1], 0x80
    jz .ret
    mov rcx, [rax+0x58]
    test rcx, rcx
    jz .ret
    or byte [rax+0x1E1], 0x40
    or word [rcx+0x114], 0x10
    mov dword [rel $$+0xBE8], 1
    sub dword [rel $$+0xB80], 1
    jg .ret
    mov dword [rel $$+0xB80], 8
    push rbp
    push rbx
    push r12
    push r13
    push r14
    push r15
    sub rsp, 0x28
    mov rax, [rel $$+0x9E8]
    mov rax, [rax]
    test rax, rax
    jz .out
    mov rbx, [rax+0x60]
    test rbx, rbx
    jz .out
    mov r12, [rbx+0x288]            ; no floor yet: the game is still placing the character
    test r12, r12
    jz .out
    cmp word [rbx+0x29C], 0         ; floor locked / the game's own floor search pending
    jne .out
    mov rax, [rbx+0x3B0]
    test rax, rax
    jz .out
    mov r13, [rax+0x68]
    test r13, r13
    jz .out
    cmp qword [r13+0xA8], 0         ; touching the ground: the game does it itself
    jne .out
    cmp qword [rbx+0x58], 0
    je .out
    mov rax, [rel $$+0xB98]
    mov r14, [rax]
    test r14, r14
    jz .out
    mov r14, [r14+0x28]
    test r14, r14
    jz .out
    cmp qword [r14+8], 0
    je .out
    vmovups xmm0, [r13+0x1E0]
    vmovaps [rel $$+0xBA0], xmm0
    vmovss xmm1, [r13+0x1E4]
    vaddss xmm1, xmm1, [rel $$+0xBDC]
    vmovss [rel $$+0xBA4], xmm1
    mov r15d, 10                    ; at most this many casts
    mov ebp, 0x29                   ; the layer the game's floor search after a load uses (image 0x19EC030)
.cast:
    mov rdi, r14
    mov esi, ebp
    lea rdx, [rel $$+0xBA0]
    lea rcx, [rel $$+0xBB0]
    mov rax, [rbx+0x58]
    mov r8, [rax+0x20]
    lea r9, [rel $$+0xBD0]
    lea rax, [rel $$+0xBC0]
    mov [rsp], rax
    mov qword [rsp+8], 0
    lea rax, [rel $$+0xBD4]
    mov [rsp+0x10], rax
    vmovss xmm0, [rel $$+0xBD8]
    call [rel $$+0xB88]
    test eax, eax
    js .none
    cmp eax, 0x7FFFFFFF
    je .none
    mov rcx, [r14+8]
    mov rcx, [rcx+0x20]
    mov eax, eax
    lea rax, [rax+rax*8]
    shl rax, 4
    mov rcx, [rcx+rax+0x88]
    test rcx, rcx
    jz .below
    mov rcx, [rcx]
    test rcx, rcx
    jz .below
    cmp word [rcx+8], 0             ; 0 = map floor (1 = object)
    jne .below
    mov rsi, [rcx+0x10]
    test rsi, rsi
    jz .below
    test byte [rsi+0xC0], 1         ; switched off parts are skipped, as in the game
    jz .below
    mov rax, [rsi+0x20]
    test rax, rax
    jz .found
    mov rcx, [rsi+0x18]
    mov rcx, [rcx+0x88]
    cmp dword [rcx], 3
    jb .old
    mov rax, [rax+0xB8]
    jmp .kind
.old:
    mov rax, [rax+0x70]
.kind:
    movzx eax, byte [rax]           ; the kinds of floor the game never takes as current (death planes, triggers...)
    sub eax, 9
    cmp eax, 15
    ja .found
    mov ecx, 0xDFFD
    bt ecx, eax
    jc .below
.found:
    cmp rsi, r12
    je .out
    mov rdi, rbx
    call [rel $$+0xB90]
    inc dword [rel $$+0xB84]
    jmp .out
.none:
    cmp r15d, 10                    ; nothing at all: once more with the layer the landing ray cast uses
    jne .out
    cmp ebp, 0x29
    jne .out
    mov ebp, 0x2B
    jmp .cast
.below:
    dec r15d
    jz .out
    vmovss xmm0, [rel $$+0xBC4]
    vsubss xmm0, xmm0, [rel $$+0xBE0]
    vmovss [rel $$+0xBA4], xmm0
    jmp .cast
.out:
    add rsp, 0x28
    pop r15
    pop r14
    pop r13
    pop r12
    pop rbx
    pop rbp
.ret:
    ret
