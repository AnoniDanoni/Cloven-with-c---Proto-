# Cloven Revit

Plugin nativo C# para Revit com os comandos, filtros e recursos do Clover original do pyRevit.
Ele aparece no Revit, nao no Navisworks. Para o fluxo "Navis 2016", compile e instale na pasta de addins do Revit 2016; o NWC usa o Navisworks 2016 Exporter instalado na maquina.

- NWC: vista 3D `Navisworks` ou todas as vistas 3D contendo `navis`
- DWG: vista 3D `Navisworks` ou todas as vistas 3D contendo `navis`
- IFC: IFC2x3 e IFC4 usando a vista 3D `Navisworks`
- PurgeUnused: limpeza recursiva de materiais, tipos, famílias e outros elementos não utilizados, por até 50 iterações, seguida de salvamento.
- Sets Manager: criação, atualização sem duplicatas, remoção de entradas e análise de arquivos TXT por pasta.
- Arquivaria: remoção de `_desanexado` dos nomes de arquivos e backup em lote, com hierarquia de pastas, sobrescrita ou versões datadas.
- Resources: tutorial original do Clover em PowerPoint.
- Salvar RVT Desanexado: selecione varios RVT/RFA (ou TXT com caminhos) e a pasta de destino. Abre cada arquivo desanexado, descartando os worksets, salva com o nome original e fecha. Nao depende de vistas; destinos existentes nao sao sobrescritos. Exibe sucessos e falhas ao final.

A selecao de arquivos reabre apos cada confirmacao para adicionar arquivos de outras pastas. Clique em Cancelar para concluir e escolher o destino; arquivos repetidos sao ignorados. Cancelar sem selecionar arquivos encerra o comando.

Os conversores manuais de vista única exigem o nome exato `Navisworks`. As vistas múltiplas aceitam `navis` em qualquer combinação de maiúsculas e minúsculas e usam os nomes `Modelo - Vista`, removendo os marcadores de exportação. O NWC único inclui vínculos e o múltiplo exporta com `ExportLinks` desabilitado. DWG usa ACAD 2013 e sólidos ACIS.

## Instalação e atualização

Feche o Revit e execute na pasta do projeto:

```powershell
.\install-atlas.ps1 -Compilar
```

O instalador detecta as versões do Revit instaladas com a API disponível, compila o C# e registra o complemento automaticamente no AppData. Requer MSBuild e .NET Framework 4.8 Developer Pack, com as APIs das versões instaladas do Revit. Para uma versão específica, execute `.\install-atlas.ps1 -Compilar -Versoes 2024`. Para distribuir builds já preparados em `bin`, execute `.\install-atlas.ps1`.

O manifesto, o componente C# compilado, os ícones e o tutorial original ficam em `%APPDATA%` do usuário atual. A instalação e as próximas atualizações dispensam administrador. As APIs do Revit são referenciadas a partir da instalação existente. Se houver um manifesto compartilhado com o mesmo nome, o Revit carrega o manifesto do usuário. [Registro de complementos do Revit](https://help.autodesk.com/cloudhelp/2024/ENU/Revit-API/files/Revit_API_Developers_Guide/Introduction/Add_In_Integration/Revit_API_Revit_API_Developers_Guide_Introduction_Add_In_Integration_Add_in_Registration_html.html)

```text
%APPDATA%\Autodesk\Revit\Addins\2016\Cloven.Revit.addin
%APPDATA%\Autodesk\Revit\Addins\2016\Cloven\AtlasBridge\<revisão>\Cloven.Revit2016.dll
```

O instalador guarda uma cópia `.before-atlas` do manifesto existente. Abra ou reinicie o Revit para carregar a atualização e procure a aba `Cloven`.

As versões 2016, 2018 e 2024 usam o projeto .NET Framework 4.8. Para compilar com as APIs de outro local use `msbuild src\Cloven.Revit\Cloven.Revit.csproj /p:RevitVersion=2016 /p:RevitInstallDir="D:\Autodesk\Revit 2016"`.

## Observacoes de API

O NWC usa reflexao para localizar o overload de `Document.Export` que recebe `NavisworksExportOptions`, evitando quebrar entre assinaturas de API. Mesmo assim, ele depende do Navisworks Exporter instalado para a versao do Revit.

O IFC4 usa `Enum.Parse` para evitar referencia direta ao membro no compile. Se uma instalacao antiga nao suportar IFC4, o comando falha no runtime e o relatorio mostra o erro.

O PurgeUnused replica as etapas de limpeza do IronPython, incluindo as regras do Performance Adviser. As versões antigas da API sem `GetDependentElements` ficam limitadas às verificações disponibilizadas por elas, assim como o script original.

## ATLAS

O Cloven recebe os arquivos novos/desatualizados do ATLAS por named pipe local (`ClovenAtlas-<PID>`), restrito ao usuario atual. O protocolo JSON usa `PING`, `RUN` e `STATUS`; o lote tem identificador unico para evitar duplicacao nos reenvios. A execucao dos mesmos exportadores ocorre por `ExternalEvent`, inclusive sem projeto ativo.

No ATLAS, verifique as pastas e selecione **Atualizar no Revit**. Escolha a versão, os modelos novos, desatualizados ou ambos e o comando Cloven. O formato automático usa IFC2x3 ou a vista única para NWC e DWG, conforme o mapeamento. Nos comandos com múltiplas vistas, o arquivo principal usa a vista `Navisworks`, quando presente, e os demais recebem o nome da vista no final.

O ATLAS mostra o resultado por arquivo e salva o log em `%LOCALAPPDATA%\Atlas\logs`. Os exportadores usam modelos RVT/RFA conforme as limitações de cada formato. Modelos já abertos e destinos repetidos no lote aparecem como falhas no relatório.
