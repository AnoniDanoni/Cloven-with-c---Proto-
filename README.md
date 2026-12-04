# Cloven Revit Exporters

Plugin nativo C# para Revit com os exportadores do `cloven.tab`.
Ele aparece no Revit, nao no Navisworks. Para o fluxo "Navis 2016", compile e instale na pasta de addins do Revit 2016; o NWC usa o Navisworks 2016 Exporter instalado na maquina.

- NWC: vista 3D `Navisworks` ou todas as vistas 3D contendo `navis`
- DWG: vista 3D `Navisworks` ou todas as vistas 3D contendo `navis`
- IFC: IFC2x3 e IFC4 usando a vista 3D `Navisworks`
- Salvar RVT Desanexado: selecione varios RVT/RFA (ou TXT com caminhos) e a pasta de destino. Abre cada arquivo desanexado, descartando os worksets, salva com o nome original e fecha. Nao depende de vistas; destinos existentes nao sao sobrescritos. Exibe sucessos e falhas ao final.

A selecao de arquivos reabre apos cada confirmacao para adicionar arquivos de outras pastas. Clique em Cancelar para concluir e escolher o destino; arquivos repetidos sao ignorados. Cancelar sem selecionar arquivos encerra o comando.

## Build

Feche o Revit antes de compilar.

```bat
build-version.bat 2016
build-version.bat 2018
build-version.bat 2024
```

Ou, para todas as versoes instaladas entre 2016 e 2026:

```bat
build-all.bat
```

O projeto usa `.NET Framework 4.8` porque e o developer pack disponivel nesta maquina. O codigo evita APIs modernas de .NET e referencia por padrao:

```text
C:\Program Files\Autodesk\Revit <versao>\RevitAPI.dll
C:\Program Files\Autodesk\Revit <versao>\RevitAPIUI.dll
```

Para outro caminho:

```bat
msbuild src\Cloven.Revit\Cloven.Revit.csproj /p:RevitVersion=2016 /p:RevitInstallDir="D:\Autodesk\Revit 2016"
```

## Install

```bat
install-version.bat 2016
install-version.bat 2018
```

Cada versao precisa do seu build, porque cada Revit carrega a sua propria `RevitAPI.dll`.

Para o Revit 2016, depois de instalar, confirme estes arquivos:

```text
%APPDATA%\Autodesk\Revit\Addins\2016\Cloven.Revit.addin
%APPDATA%\Autodesk\Revit\Addins\2016\Cloven\Cloven.Revit2016.dll
```

Ao abrir o Revit 2016, procure a aba `Cloven`. Se a aba customizada falhar no Revit 2016, o painel aparece como `Cloven` dentro da aba `Add-Ins`.

## Observacoes de API

O NWC usa reflexao para localizar o overload de `Document.Export` que recebe `NavisworksExportOptions`, evitando quebrar entre assinaturas de API. Mesmo assim, ele depende do Navisworks Exporter instalado para a versao do Revit.

O IFC4 usa `Enum.Parse` para evitar referencia direta ao membro no compile. Se uma instalacao antiga nao suportar IFC4, o comando falha no runtime e o relatorio mostra o erro.

## ATLAS

O Cloven recebe os arquivos novos/desatualizados do ATLAS por named pipe local (`ClovenAtlas-<PID>`), restrito ao usuario atual. O protocolo JSON usa `PING`, `RUN` e `STATUS`; o lote tem identificador unico para evitar duplicacao nos reenvios. A execucao dos mesmos exportadores ocorre por `ExternalEvent`, inclusive sem projeto ativo.

No ATLAS: verificar pastas, clicar em Atualizar e selecionar o Revit. O formato e o destino seguem cada configuracao; IFC usa IFC2x3, NWC/DWG/IFC usam a vista 3D Navisworks. Entradas RVT/RFA sao aceitas; outros formatos, modelos ja abertos e destinos repetidos no lote retornam falha por arquivo. O ATLAS mostra o resultado e salva o log em `%LOCALAPPDATA%\Atlas\logs`.

Depois do build, instale com `powershell -ExecutionPolicy Bypass -File .\install-atlas.ps1`. Por padrao instala 2016, 2018 e 2024; use `-Versoes 2024` para uma versao. O instalador atualiza o manifesto existente, guarda a copia `.before-atlas` e instala em `Cloven\AtlasBridge` para permitir preparar a atualizacao com a DLL antiga em uso. Reinicie o Revit para ativar. Nao executa o instalador da pasta teste nem altera seu complemento.
