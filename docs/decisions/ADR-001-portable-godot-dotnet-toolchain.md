# ADR-001 — Portable Godot 4.7.2 .NET Toolchain and `.NET 8` Target Framework

- **Status:** Aceita (provisória para M0; sujeita a revisão se M1 revelar incompatibilidade de renderer/hardware)
- **Data:** 2026-11-27
- **Autor:** Google Antigravity (M0 Foundation)
- **Aprovação humana necessária:** Não para escopo M0 (sem custo, sem alteração global, sem download grande opcional). Instalação de export templates (~1,15 GB) e Blender fica condicionada a autorização futura.

## Contexto
A inspeção inicial do ambiente revelou:
- `.NET SDK 10.0.401` instalado globalmente, com runtimes `.NET 8.0.23`, `9.0.3` e `10.0.12`.
- `Godot Engine 4.7.1` instalado via WinGet (`GodotEngine.GodotEngine`), porém edição **Standard (GDScript)** sem suporte `.NET/C#`.
- Templates de exportação em `%APPDATA%\Godot\export_templates\4.7.1.stable` (não-Mono).
- Regras do projeto proíbem desinstalar programas existentes, alterar configurações globais, realizar gastos ou baixar pacotes grandes opcionais sem autorização.

## Alternativas Consideradas
1. **Substituir/instalar Godot Mono globalmente via WinGet:** Rejeitada no M0 porque alteraria pacotes globais do sistema e poderia conflitar com instalações existentes; além disso WinGet sem elevação não cria aliases de linha de comando.
2. **Usar Godot 4.7.1 Standard (GDScript) e adiar C#:** Rejeitada pois viola a arquitetura aprovada (`DEC-009` / `TECHNICAL_ARCHITECTURE.md`: Godot 4 .NET + C# e Core .NET puro compartilhado).
3. **Instalar Godot 4.7.2 .NET (Mono) portátil em diretório isolado e ignorado pelo Git (`.tools/godot-dotnet/`):** Escolhida. Pacote oficial ZIP (111,18 MB, licença MIT, verificado por SHA-512), zero impacto global, preserva Godot 4.7.1 Standard intacto e traz `Godot.NET.Sdk 4.7.2` empacotado localmente.

## Evidências
- Verificação SHA-512 exata contra `SHA512-SUMS.txt` oficial da release `4.7.2-stable`.
- `Godot_v4.7.2-stable_mono_win64_console.exe --version` retornou `4.7.2.stable.mono.official.ed1daf0bf`.
- `.NET SDK 10.0.401` compila e executa `net8.0` (LTS) nativamente com o runtime `Microsoft.NETCore.App 8.0.23` já presente.

## Decisão
- Adotar **Godot 4.7.2 .NET (Mono) portátil** em `.tools/godot-dotnet/` (gitignored), configurável via variável de ambiente `GODOT_DOTNET_EXE`.
- Fixar `<TargetFramework>net8.0</TargetFramework>` nos projetos `Core`, `Application`, `SimulationLab`, `Game` e `Tests` (LTS e compatível com `Godot.NET.Sdk/4.7.2`).
- **Não** baixar automaticamente `Godot_v4.7.2-stable_mono_export_templates.tpz` (1.146,89 MB) nem Blender no M0; manter exportação Windows classificada como `BLOCKED` até instalação autorizada dos templates Mono.
- **Não** congelar renderer (`Forward+` vs `Mobile` vs `Compatibility`) no M0; medir na GPU real (`Intel Iris Xe Graphics`) durante o piloto M1.

## Consequências
- **Positivas:** Ambiente 100% isolado, reproduzível, auditável e livre de alterações no sistema operacional ou em outros projetos.
- **Limitações conhecidas:** Exportação de executável Windows standalone permanece `BLOCKED` até instalação dos templates `4.7.2.stable.mono`; produção 3D procedural aguarda Blender no M1.
