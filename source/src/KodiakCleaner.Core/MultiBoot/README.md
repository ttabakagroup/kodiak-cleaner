# Multi-Boot USB start-up files

Unchanged copies of the signed UEFI start-up files from Ubuntu 24.04.5 (ubuntu-24.04.5-live-server-amd64.iso, folder EFI/boot):

| File | What it is | Licence | SHA-256 |
|---|---|---|---|
| bootx64.efi | shim, signed by Microsoft's UEFI CA | BSD-2-Clause | 6fe6e1bcbe6cf6baec8e056d40361ca1aa715cc04ddcc2855351de060b84350b |
| grubx64.efi | GRUB 2, signed by Canonical | GPL-3.0-or-later | 52b8b3503d3efabfac8793f07e1db5d22c51d90ebb5b6319962fab5d02f49956 |
| mmx64.efi | MokManager (part of shim) | BSD-2-Clause | d2fa8e52fddc99dad94a0009fee23cb2478c28373b777d50b2f784eb4e96f88e |

Source code: https://launchpad.net/ubuntu/+source/shim-signed, https://launchpad.net/ubuntu/+source/shim,
https://launchpad.net/ubuntu/+source/grub2-signed and https://launchpad.net/ubuntu/+source/grub2 (noble).
They are embedded in KodiakCleaner.Core and written to a multi-boot drive's KODIAK BOOT partition as they are.
