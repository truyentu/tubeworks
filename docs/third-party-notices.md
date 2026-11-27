# Third-Party Software Notices & Licensing

This distribution (`Tube Works` — Standalone Workstation & Controller Integration SDK) incorporates or dynamically links the third-party software components listed below.

---

## 1. Open CASCADE Technology (OCCT) 7.9.1

- **Files (`worker/` subdirectory only):** `TKernel.dll`, `TKMath.dll`, `TKG2d.dll`, `TKG3d.dll`, `TKGeomBase.dll`, `TKBRep.dll`, `TKGeomAlgo.dll`, `TKTopAlgo.dll`, `TKPrim.dll`, `TKBO.dll`, `TKBool.dll`, `TKFeat.dll`, `TKFillet.dll`, `TKHLR.dll`, `TKMesh.dll`, `TKOffset.dll`, `TKOpenGl.dll`, `TKService.dll`, `TKShHealing.dll`, `TKV3d.dll`, `TKCDF.dll`, `TKLCAF.dll`, `TKCAF.dll`, `TKVCAF.dll`, `TKDE.dll`, `TKXSBase.dll`, `TKDESTEP.dll`, `TKDEIGES.dll`, `TKXCAF.dll`
- **License:** GNU Lesser General Public License v2.1 (`LGPL-2.1-only`) with the **Open CASCADE Technology Exception 1.0**.
- **Compliance & Relinking Notice:** All OCCT libraries are distributed unmodified as dynamic-link libraries (`.dll`) inside the isolated `worker/` directory (`docs/native-dependencies.json` SHA-256 verified) so users may inspect or replace compatible LGPL shared libraries. No OCCT binaries are statically linked into `.NET Framework 4.8.1` host assemblies (`Tube.Contracts`, `Tube.Transport`, `Tube.Client`, `Tube.Wpf`, `Tube.Standalone`).
- **Source Reference:** https://dev.opencascade.org/

---

## 2. Macad3D Managed/Native OCCT Bridge (`v4.4.2193`)

- **Files (`worker/` subdirectory only):** `Macad.Occt.dll`, `Macad.Managed.dll` (pinned commit `f67b25223fe9f35219e1d1f43d8eb19284f79be9`)
- **License:** MIT License (`MIT`)
- **Copyright:** Copyright (c) TobiasKi / Macad3D Contributors.
- **Notice:** Permission is hereby granted, free of charge, to any person obtaining a copy of this software and associated documentation files, to deal in the Software without restriction, subject to inclusion of the copyright and MIT license notice.

---

## 3. Intel oneAPI Threading Building Blocks (`oneTBB`)

- **Files (`worker/` subdirectory only):** `tbb12.dll`, `tbbmalloc.dll`
- **License:** Apache License, Version 2.0 (`Apache-2.0`)
- **Copyright:** Copyright (c) Intel Corporation.

---

## 4. The FreeType Project

- **Files (`worker/` subdirectory only):** `freetype.dll`
- **License:** The FreeType Project License (`FTL`) / GPLv2 dual license (used under `FTL`).
- **Attribution:** Portions of this software are copyright (c) The FreeType Project (`www.freetype.org`). All rights reserved.

---

## 5. Microsoft .NET Runtime & Libraries (`.NET 10.0.15` & C++/CLI `Ijwhost`)

- **Files (`dotnet/` & `worker/Ijwhost.dll`):** Portable `.NET 10.0.15` WindowsDesktop & CoreCLR runtime (`dotnet.exe`, `host/`, `shared/`, `LICENSE.TXT`, `ThirdPartyNotices.txt`) and `Ijwhost.dll`.
- **License:** MIT License (`MIT`)
- **Copyright:** Copyright (c) .NET Foundation and Contributors.
