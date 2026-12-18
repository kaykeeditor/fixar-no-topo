# Fixar no topo

Deixa pastas e atalhos sempre no começo da lista do Explorer do Windows 11.

## Solução em uso: Windhawk + Explorer Item Pins

A fixação é feita dentro do próprio Explorer: funciona em qualquer ordenação e não muda nomes nem datas.

### Instalar de novo (PC novo ou formatado)

1. Instale o Windhawk (versão usada: 1.7.3):
   ```powershell
   winget install --id RamenSoftware.Windhawk -e
   ```
2. No Windhawk, vá em **Explorar**, procure **Explorer Item Pins** (autor: CTravkin, versão usada: 1.3.25) e clique em **Instalar**.
3. Feche e abra de novo as janelas do Explorer.

Página da modificação: https://windhawk.net/mods/explorer-item-pins

### Usar

Selecione a pasta ou o atalho e clique no alfinete na barra do Explorer, ou use botão direito > **Fixar no topo**. Para soltar, use **Desafixar do topo**.

As fixações ficam guardadas no PC, não neste repositório. Desinstalar a modificação apaga todas.

### Se der problema

- **Explorer travando** (principalmente após atualização do Windows): desative a modificação no Windhawk.
- **Outro programa travando** (Photoshop, Premiere): em Explorer Item Pins > Configurações > Caixas de diálogo, desligue as três opções e salve.

Testado no Windows 11 26H2, compilação 26300.10251, em 18/12/2026.

## Plano B: programa próprio (`FixarNoTopo.cs`)

Primeira versão, feita do zero e já desinstalada. Não depende do Windhawk nem altera o Explorer, mas usa um truque: as datas do item fixado viram 2099 e ele ganha um 📌 no nome exibido. Só funciona ordenando por nome (A→Z) ou por data (mais recente primeiro).

```powershell
powershell -ExecutionPolicy Bypass -File .\compilar.ps1
```

Isso gera o `FixarNoTopo.exe`; dê dois cliques nele para instalar. Os testes estão em `testar.ps1`, e os detalhes de uso em `LEIA-ME.txt`.

Não use os dois ao mesmo tempo.
