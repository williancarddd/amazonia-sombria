# Amazônia Sombria

**As Luzes Mortas da Mata-Mãe** é um RPG de ação offline, em português, ambientado em uma floresta amazônica de folclore sombrio e terror ancestral. Feito em C# com MonoGame e SQLite, para Windows e Linux, com câmera de cima, cenário 3D e personagens em sprites (estilo HD-2D).

> Versão 0.1.0, em desenvolvimento. A campanha tem 8 missões; o andamento está no [plano de desenvolvimento](docs/PLANO_DESENVOLVIMENTO.md).

![Menu principal](docs/images/menu-principal.jpg)

## A jornada

Seu pai morreu quando você era pequeno. Restavam você, sua mãe Yara e a Mata-Mãe. Agora a mata voltou a engolir gente, e o Ancião Kauê diz saber quem você procura.

- **5 Caminhos**, escolhidos no Totem e fixos em cada perfil.
- **7 regiões**, da Clareira do Mestre à Cratera das Luzes.
- **8 missões** principais, com prólogo e epílogo ilustrados.
- Ciclo de **Hora Clara, Boca da Noite e Breu**: à noite as trilhas ficam mais letais.
- **3 dificuldades:** Fácil, Normal e Difícil.

| | |
|---|---|
| ![Prólogo](docs/images/prologo.jpg) <br> Prólogo | ![Clareira do Mestre](docs/images/clareira.jpg) <br> Clareira do Mestre |
| ![Combate](docs/images/combate.jpg) <br> Habilidades em combate | ![Diálogo](docs/images/dialogo.jpg) <br> Diálogos com retratos |
| ![Totem dos Cinco Caminhos](docs/images/totem-caminhos.jpg) <br> Totem dos Cinco Caminhos | ![Raízes do Caminho](docs/images/raizes-do-caminho.jpg) <br> Raízes do Caminho |
| ![Bornal](docs/images/bornal.jpg) <br> Bornal e equipamentos | ![Mapa da Mata-Mãe](docs/images/mapa.jpg) <br> Mapa da Mata-Mãe |

As imagens de telas avançadas foram capturadas no modo de desenvolvimento, com itens e habilidades já liberados.

## Instalar e jogar

**Requisitos**

- Windows ou Linux de 64 bits, com placa de vídeo compatível com OpenGL.
- [SDK do .NET 10](https://dotnet.microsoft.com/download/dotnet/10.0).
- Git.

**Rodar**

```bash
git clone https://github.com/williancarddd/amazonia-sombria.git
cd amazonia-sombria
dotnet run --project src/AmazoniaSombria.Client -c Release
```

O banco de conteúdo e o relevo já vêm gerados no repositório: não é preciso nenhum passo extra.

**Gerar um executável independente** (não exige .NET instalado na máquina de destino):

```bash
# Linux
dotnet publish src/AmazoniaSombria.Client -c Release -r linux-x64 --self-contained true -p:PublishSingleFile=true -o dist/linux

# Windows
dotnet publish src/AmazoniaSombria.Client -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -o dist/windows
```

Distribua a pasta inteira: o executável precisa da pasta `Content/` e das bibliotecas ao lado dele.

No Linux, `tools/install_linux_desktop_entry.sh` cria um atalho do jogo no menu de aplicativos.

## Como jogar

1. Escolha **Iniciar Jornada** e um perfil.
2. Ouça o Ancião Kauê na Clareira e escolha seu Caminho no **Totem**.
3. Siga o objetivo mostrado abaixo do minimapa. O **Quadro de Incumbências** (`J`) guarda missões e pistas.
4. Descanse e salve nas **Fogueiras de Pedra**. Ao cair, você volta à última e o equipamento perde durabilidade.
5. Repare o equipamento com Pergaminho de Benzedura, comprado com Âmbar nas Cabanas de Troca.

| Caminho | Estilo | Lema |
|---|---|---|
| Pedra | Dano em área, corpo a corpo | "Quebro o chão sob vários inimigos de uma vez." |
| Estações | Controle, à distância | "Dobro chuva, vento e névoa para ditar o ritmo da luta." |
| Flora | Atirador, à distância | "Abato a ameaça antes que chegue perto." |
| Mortos | Furtivo, corpo a corpo | "Desapareço na cinza e finalizo pelas costas." |
| Animais | Ágil, corpo a corpo | "Caço em movimento, entrando e saindo sem ser tocado." |

A cada Grau você distribui Força, Destreza, Vigor e Espírito; a cada Grau par, escolhe um de dois ramos nas **Raízes do Caminho**.

## Controles

| Ação | Tecla padrão |
|---|---|
| Andar | `W` `A` `S` `D` ou setas |
| Ir até o ponto / interagir | Botão esquerdo do mouse |
| Ataque básico | Botão direito do mouse |
| Habilidades | `1` a `7` |
| Marcar alvo | `C` ou botão do meio |
| Correr | `Shift` esquerdo |
| Esquiva | `Ctrl` esquerdo |
| Salto | `Espaço` |
| Interagir | `E` |
| Extrato de Sangue-de-Dragão (Vitalidade) | `Q` |
| Caldo de Guaraná (Seiva) | `R` |
| Ferramenta (Cabaça de Fumaça) | `F` |
| Bornal (mochila) | `B` |
| Girar o personagem no Bornal | `Q` / `E` |
| Mapa da Mata-Mãe | `Tab` |
| Raízes do Caminho | `K` |
| Quadro de Incumbências | `J` |
| Pergaminho das Cinzas (viajar) | `T` |
| Salvar na Fogueira | `F5` |
| Pausa | `Esc` |
| Aproximar a câmera | Roda do mouse |
| Capturar a tela | `F12` |

Menus aceitam `Enter` para confirmar; o menu inicial, o prólogo e os diálogos aceitam também `Espaço`.

## Configurações

Abra **Configurações** no menu principal ou na pausa. Há três abas.

### Geral

![Configurações gerais](docs/images/config-geral.jpg)

| Opção | O que faz |
|---|---|
| Volume Geral, Efeitos, Interface, Ambiente, Música | Controlam cada grupo de som separadamente |
| Tela Cheia, Resolução, Sincronização Vertical | Ajustes de vídeo |
| Dificuldade Padrão | Dificuldade sugerida ao iniciar uma nova jornada |
| Nomes dos Moradores | Mostra ou oculta os nomes sobre os moradores |
| Lançar Habilidades | **Ao Segurar** mostra a mira e dispara ao soltar; **Instantâneo** dispara ao apertar |
| Indicador de Alcance do Ataque | Mostra o alcance máximo dos ataques à distância |

### Controles

Clique em uma ação e pressione a nova tecla. Se a tecla já estiver em uso, o jogo troca as duas. `Enter`, `Esc`, as setas, `F3` e `F12` são reservadas.

![Configurações de controles](docs/images/config-controles.jpg)

### Manual

Teclado e mouse desenhados na tela, com a explicação de cada comando ao passar o cursor.

![Manual no jogo](docs/images/config-manual.jpg)

### Onde ficam os arquivos

| Sistema | Pasta |
|---|---|
| Linux | `~/.local/share/AmazoniaSombria/` (ou `$XDG_DATA_HOME/AmazoniaSombria/`) |
| Windows | `%APPDATA%\AmazoniaSombria\` |

Ali ficam `settings.json` (configurações), `saves/` (perfis), `logs/` e `screenshots/`. Apagar `settings.json` restaura os padrões.

## Desenvolvimento

```bash
dotnet build AmazoniaSombria.sln
dotnet test AmazoniaSombria.sln
```

| Pasta | Conteúdo |
|---|---|
| `src/AmazoniaSombria.Core` | Regras do jogo, sem dependência de vídeo, disco ou banco |
| `src/AmazoniaSombria.Infrastructure` | SQLite, saves, mapas do Tiled, localização e configurações |
| `src/AmazoniaSombria.Client` | MonoGame: cenas, entrada, áudio, renderização e interface |
| `tests/` | Testes de domínio, persistência, conteúdo e cliente |
| `data/seed/` | Conteúdo do jogo em SQL (missões, inimigos, itens, habilidades) |
| `Content/` | Arquivos usados pelo jogo em execução |
| `content-src/` | Fontes de autoria: arte crua, Blender e projeto do Tiled |
| `tools/` | Geração de banco, relevo, shaders, modelos, áudio e folhas de sprite |
| `docs/` | Design, especificação técnica e dados |

**Depois de editar:**

- schema ou seeds: `dotnet run --project tools/DataBuilder`;
- mapas no Tiled: `python3 tools/build_heightmap.py`.

Os scripts de `tools/` usam Python 3 (vários também Pillow ou Blender) e só são necessários para recriar assets.

Na compilação Debug (`dotnet run` sem `-c Release`), o menu principal tem o **Modo Dev**, que libera regiões, itens e pontos para teste, e `F3` mostra o painel de desempenho.

### Documentação

> **Atenção:** os documentos de história revelam o final do jogo.

- [Especificação técnica](docs/ESPECIFICACAO_TECNICA.md): arquitetura e decisões.
- [Contexto técnico](docs/CONTEXTO_IA.md): mapa rápido dos módulos e invariantes.
- [GDD](docs/GDD_ESQUELETO.md), [história](docs/GDD_HISTORIA.md), [roteiro](docs/GDD_ROTEIRO_MISSOES.md), [dicionário](docs/GDD_DICIONARIO.md) e [contrato narrativo](docs/NARRATIVA_CONTRATO.md).
- [Catálogo de assets](docs/GDD_ASSETS.json), [schema](docs/database_schema.sql) e [modelo de dados](docs/DATABASE_DESIGN.md).
- [AGENTS.md](AGENTS.md): regras para agentes de IA que trabalham no repositório.

## Licenças

| O quê | Licença |
|---|---|
| Código, testes, scripts e documentação técnica | [MIT](LICENSE) |
| Arte, modelos, mapas, imagens, história e textos próprios | [CC BY-NC 4.0](LICENSE-ASSETS.txt): use e adapte com crédito, sem fins comerciais |
| Assets marcados como CC0 no catálogo e nos créditos de áudio | CC0 |
| Material de terceiros | A licença de cada autor |

Ao reutilizar a arte ou a história, credite "Amazônia Sombria, de William Cardoso e Walace Cardoso". Parte da arte foi gerada por IA, e o projeto usa material de terceiros: veja [CREDITS.md](CREDITS.md), os [créditos de áudio](Content/Audio/CREDITS.md) e os [avisos de código de terceiros](THIRD_PARTY_NOTICES.md).
