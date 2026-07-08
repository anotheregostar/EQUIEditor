# Roadmap Notes

## Current: v1.11.2

v1.11.2 patches build warnings, Preview Mode outlines, label overlays, and decal/template resolution. v1.11 added Decal support, stronger default-folder resource discovery, and cleaner Preview Mode outlines. v1.10 added UI project include loading and DDS texture support.

The editor now recursively resolves `EQUI.xml` include chains, including relative default-folder references such as `../default/EQUI.xml`. This allows templates and animations defined outside the currently edited window XML to be used for texture/template preview.

## Still planned

- More accurate TabBox/Page layout fidelity
- Better full EQ window chrome emulation
- More complete DrawTemplate rendering behavior
- Optional character UI `.ini` overlay for runtime top-level window sizes/positions
- Full UI-folder project mode
