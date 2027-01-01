# ActionMask's helper. Build: clang -c -target x86_64-linux-gnu actionmask.asm && objcopy -O binary -j .text, then paste the
# bytes into ActionMask.cs. The data block is filled in by ActionMask.cs.
#
# Act_Move (c0000.hks) asks, in this order:
#   request 17 (B let go) and effect 390 or 391 (sprinting)  -> jump
#   request 17                                               -> roll / dash
#   request 16                                               -> backstep
# so the first question about 17 is the jump's and the next one is the roll's. Where the script itself was changed to jump on L3
# (LanternEngine's option), it asks 13 instead of the first 17.
# step: 0 = anything else, 1 = the next 17 is the roll's, 2 = answer "sprinting", 3 = answer "not sprinting" (then the roll's).
.intel_syntax noprefix
.text
request:                            # instead of: mov rax, [rax]; jmp back. ecx = request, [rbx] = character
    mov rax, [rax]
    jmp 1f
    .org 0x18
mask:    .quad -1
options: .byte 0                    # 1 = no roll, 2 = jump on L3
step:    .byte 0
    .org 0x28
magic:   .quad 0x32455645564F4D48   # tells this helper from the one of earlier versions
man:     .quad 0                    # &WorldChrMan
back:    .quad 0                    # image 0x1A13843
effects: .quad 0                    # image 0x1A142F8
answer:  .quad 0                    # image 0x1A1574A
result:  .quad 0                    # image 0x53E3BE0
    .org 0x60
1:  and rax, [rip + mask]
    cmp byte ptr [rip + options], 0
    je 9f
    mov rdx, [rip + man]
    mov rdx, [rdx]
    test rdx, rdx
    je 9f
    mov rdx, [rdx + 0x60]
    cmp rdx, [rbx]
    jne 9f                          # another hunter: leave it alone
    movzx edx, byte ptr [rip + options]
    movzx esi, byte ptr [rip + step]
    mov byte ptr [rip + step], 0
    cmp ecx, 17
    je 4f
    cmp ecx, 13
    jne 2f
    mov byte ptr [rip + step], 1
    jmp 9f
2:  cmp ecx, 16
    je 3f
    cmp ecx, 18                     # asked instead of 16 and 17 in a script changed by an earlier version
    jne 9f
3:  test dl, 1
    je 9f
    xor eax, eax
    jmp 9f
4:  test esi, esi
    jne 3b                          # the roll's question
    mov byte ptr [rip + step], 1
    test dl, 2
    je 9f
    bt eax, 13
    jnc 5f
    or eax, 1 << 17                 # L3: jump
    mov byte ptr [rip + step], 2
    jmp 9f
5:  bt eax, 17
    jnc 9f
    mov byte ptr [rip + step], 3    # B: no jump, on to the roll's question
9:  jmp [rip + back]

    .org 0x100
effect:                             # instead of: mov rcx, [rbx+0x1C8]. eax = effect, rbx = character
    movzx ecx, byte ptr [rip + step]
    cmp ecx, 2
    jb 8f
    cmp eax, 390
    je 6f
    cmp eax, 391
    jne 8f
6:  mov rdx, [rip + man]
    mov rdx, [rdx]
    test rdx, rdx
    je 8f
    cmp rbx, [rdx + 0x60]
    jne 8f
    xor esi, esi
    cmp ecx, 2
    sete sil
    jne 7f
    mov byte ptr [rip + step], 0
7:  mov rdi, [rip + result]
    mov rdi, [rdi]
    jmp [rip + answer]
8:  mov rcx, [rbx + 0x1C8]
    jmp [rip + effects]
