<<<<<<< HEAD
version https://git-lfs.github.com/spec/v1
oid sha256:e076a2675a81c3787d12ca0643a5a65be6db768aa28cfa63f575ac55bb7541ec
size 4250
=======
################################################################################
#                                                                              #
#                                                                              #
#                        V E R T E X   A N I M A T I O N                       #
#                           T  O   O   L   K   I   T                           #
#                                                                              #
#                                                                              #
################################################################################


A HUGE THANK YOU to **[Gaxil](https://github.com/Gaxil)** and [Justin Kiesskalt](https://www.justinthegamedev.com).  
Without their expertise, support, and vision, this project would not exist.  
This repository stands on their shoulders.


=====================================================================

# Project Description #
 
=====================================================================

This repository was developed as part of a Master’s thesis at  
**Haute École Albert Jacquard (HEAJ), Game Development section**.  

The main goal: **optimize Vertex Animation Textures (VAT)** to preserve animation  
quality while reducing GPU and memory costs, especially when converting  
**Alembic files → Unity**.

Vertex Animation Textures allow complex simulations (fluids, destruction, crowds)  
to be rendered in real-time. However, they face several challenges:

- Resolution limits (often capped at 4K/8K).  
- Precision loss with 8-bit formats.  
- High GPU memory usage.  
- No mesh/texture LODs or real-time interactivity.  

This project proposes a **practical Unity URP tool** to address these limitations.


=====================================================================

# Features #
 
=====================================================================

- Automatic **Alembic → Unity** conversion:
  - Mesh + UV2 indexing
  - Two encoded textures (positions and normals)
  - Auto-configured URP material
  - Prefab ready to use

- **Custom ShaderGraph** to decode VATs per frame.  
- **Support for EXR / RGBAHalf** formats for high precision.  
- **Simple EditorWindow interface** for production workflows.  


======================================================================

# Improvements & Research Directions #
 
======================================================================

- Octahedral projection for normal compression (RGB → RG).  
- Using Alpha channel for ambient occlusion or morph weights.  
- 2D tiling instead of ultra-wide textures (8192px).  
- Handling variable topologies in animations.  
- VAT Level of Detail (LOD) and animation blending.  


======================================================================

# Repository Structure #
 
======================================================================

/Editor

   └── VATmaker_Editor.cs → Alembic → VAT Unity tool
  
/Shaders

   └── VAT_Reader.shadergraph → ShaderGraph VAT decoder
  
/Resources

   ├── Exported Meshes
  
   ├── VAT_Textures
  
   └── Prefabs
  



======================================================================

 # References & Inspirations #
 
======================================================================

- [Unity-AlembicToVAT by Gaxil](https://github.com/Gaxil/Unity-AlembicToVAT)      //more polyvalent and efficient for most needs tbh
- [VatBaker by Fuqunaga](https://github.com/fuqunaga/VatBaker)  
- SideFX: [Vertex Animation Textures Documentation](https://www.sidefx.com/tutorials/vertex-animation-textures-for-unreal/)  
- GDC Talks (Mario Palmero, 2017/2019)  

======================================================================

 # License #
 
======================================================================

This project is released for **academic and research purposes**.  
Contributions are welcome via issues and pull requests.
This is still open source for personnal or commercial purpose, since you mention it when needed and dont steal this work to make profits # T-T #
>>>>>>> 9aa019503ef9ba47d01a2fd56d0975dd5403a79e
