# Small start-up partition files (opt-in)

USB Writer > Advanced > Start-Up Partition > Small (1 MB) writes these files, unchanged, to a 1 MB FAT partition at the end of a
Windows Setup drive whose main partition is NTFS. They are separate programs that the PC's firmware runs when it starts from the
drive (a boot loader that loads an NTFS driver, then starts Windows Setup from the NTFS partition). Kodiak Cleaner doesn't run them
and isn't linked with them. The default stays Microsoft's own start-up files (best compatibility, Ted 2026-11-28).

Taken from `uefi-ntfs.img` (Pete Batard's UEFI:NTFS image, sha256 72683fa1250eeea772d3399277b434d4e55ba8dd0dc926e52d817e701fc2eb9e,
downloaded 2026-11-28 from the upstream project's res/uefi folder). Microsoft Secure Boot signed (third-party UEFI CA), so PCs
that don't trust that certificate won't start them. The loader looks for its driver under `EFI\Rufus\` (its own fixed folder
name; the folder keeps that name on the drive).

| Drive path | File | SHA-256 |
|---|---|---|
| EFI/Boot/bootx64.efi | bootx64.efi | 5e22e6209ea557fce49cdbab7d06be4fc99e65d45c4fba01da928e763776bb94 |
| EFI/Boot/bootia32.efi | bootia32.efi | 32f7c8cb505ce7b32f560a9c51fe6abe14361823a46cb1541039cb52164769c1 |
| EFI/Boot/bootaa64.efi | bootaa64.efi | 2a991a37ddfccd8152b043c3cc507bf578708ffb9f8f4c84c72a919d6c4457e3 |
| EFI/Rufus/ntfs_x64.efi | ntfs_x64.efi | d77e7f1c317a42467d3f7ade7b3e0a20996b9bf541492fbc15d6245d8d46dcac |
| EFI/Rufus/ntfs_ia32.efi | ntfs_ia32.efi | a5c02c3774c71620f4d6582495ee2d1c4df4f3cd6bd9986209f4b1f5a90933cf |
| EFI/Rufus/ntfs_aa64.efi | ntfs_aa64.efi | 887a7c62414fc1584e199fe43e12d134829a56f8d3a91db67cdddd5b98864b85 |

Licence: GNU GPL version 2 (GPL-2.0.txt here; also in THIRD-PARTY-NOTICES.txt). Source: https://github.com/pbatard/uefi-ntfs (loader,
release 2.8) and https://github.com/pbatard/ntfs-3g (driver, release 1.9). The exFAT, 32-bit Arm and RISC-V files in the image are
left out (exFAT's are GPLv3 and not Secure Boot signed). A test checks these hashes.
