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

## Instalação e atualização

```powershell
.\install-atlas.ps1
```

O instalador usa as DLLs de `bin`. Para instalar uma versão específica, execute `.\install-atlas.ps1 -Versoes 2024`. Cada versão do Revit carrega seu próprio build.

O manifesto e a DLL ficam em `%APPDATA%` do usuário atual. A instalação e as próximas atualizações dispensam administrador. Se houver um manifesto compartilhado com o mesmo nome, o Revit carrega o manifesto do usuário. [Registro de complementos do Revit](https://help.autodesk.com/cloudhelp/2024/ENU/Revit-API/files/Revit_API_Developers_Guide/Introduction/Add_In_Integration/Revit_API_Revit_API_Developers_Guide_Introduction_Add_In_Integration_Add_in_Registration_html.html)

```text
%APPDATA%\Autodesk\Revit\Addins\2016\Cloven.Revit.addin
%APPDATA%\Autodesk\Revit\Addins\2016\Cloven\AtlasBridge\<revisão>\Cloven.Revit2016.dll
```

O instalador guarda uma cópia `.before-atlas` do manifesto existente. Abra ou reinicie o Revit para carregar a atualização e procure a aba `Cloven`.

## Observacoes de API

O NWC usa reflexao para localizar o overload de `Document.Export` que recebe `NavisworksExportOptions`, evitando quebrar entre assinaturas de API. Mesmo assim, ele depende do Navisworks Exporter instalado para a versao do Revit.

O IFC4 usa `Enum.Parse` para evitar referencia direta ao membro no compile. Se uma instalacao antiga nao suportar IFC4, o comando falha no runtime e o relatorio mostra o erro.

## ATLAS

O Cloven recebe os arquivos novos/desatualizados do ATLAS por named pipe local (`ClovenAtlas-<PID>`), restrito ao usuario atual. O protocolo JSON usa `PING`, `RUN` e `STATUS`; o lote tem identificador unico para evitar duplicacao nos reenvios. A execucao dos mesmos exportadores ocorre por `ExternalEvent`, inclusive sem projeto ativo.

No ATLAS, verifique as pastas e selecione **Atualizar no Revit**. Escolha a versão, os modelos novos, desatualizados ou ambos e o comando Cloven. O formato automático usa IFC2x3 ou a vista única para NWC e DWG, conforme o mapeamento. Nos comandos com múltiplas vistas, o arquivo principal usa a vista `Navisworks`, quando presente, e os demais recebem o nome da vista no final.

O ATLAS mostra o resultado por arquivo e salva o log em `%LOCALAPPDATA%\Atlas\logs`. Os exportadores usam modelos RVT/RFA conforme as limitações de cada formato. Modelos já abertos e destinos repetidos no lote aparecem como falhas no relatório.
