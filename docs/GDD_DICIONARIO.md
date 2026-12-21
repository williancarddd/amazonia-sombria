# Dicionário Oficial do Mundo — GDD v1

> **Propósito:** Vocabulário fechado do jogo. Toda nova habilidade, item, inimigo, diálogo, área ou tabela no SQLite deve usar termos daqui (ou seguir a regra de criação abaixo) para manter coerência total de ambientação e evitar nomes aleatórios.
> **Base:** Folclore amazônico sombrio e épico + terror cósmico ancestral.
> **Documentos relacionados:** [`GDD_HISTORIA.md`](GDD_HISTORIA.md) · [`GDD_ESQUELETO.md`](GDD_ESQUELETO.md)

---

## 1. Regra de Ouro de Linguagem

### O que SEMPRE usar
- **Português brasileiro direto, concreto e sensorial:** raízes, seiva, lama, bruma, casca, garra, cinza, breu, relâmpago, enxurrada.
- **Termos amazônicos e raízes tupi suaves** (fáceis de ler e pronunciar): *igapó, igarapé, samaúma, urucum, jenipapo, timbó, juruti, Anhangá, Yvy, Pora, Curupira-eco*.
- **Tom sério e épico:** nomes curtos e pesados para ameaças; nomes orgânicos para itens e habilidades.

### Palavras PROIBIDAS no jogo (substituir sempre)
| Evitar (fora do tema ou copyright) | Usar no lugar |
|---|---|
| Mana / Chakra / MP | **Fôlego** ou **Seiva** *(recurso de habilidades)* |
| Stamina / Energia genérica | **Vigor** *(para corrida/esquiva)* / **Seiva** *(para habilidades)* |
| HP / Pontos de Vida | **Sangue** ou **Vitalidade** |
| XP / Experiência | **Marca** ou **Essência** |
| Gold / Ouro / Moedas | **Âmbar** *(resina fossilizada da mata)* |
| Poção genérica / Elixir | **Extrato** ou **Caldo** *(ex.: Extrato de Sangue-de-Dragão)* |
| Respec / Resetar build | **Rito da Muda** *(troca de caminho na base, a cada 30 min)* |
| Save Point / Checkpoint | **Marco de Cinza** ou **Fogueira de Pedra** |
| NPC / Quest | **Morador / Guardião** · **Rastro / Incumbência** |
| Ninja / Samurai / Kunai / Dojo | **Rastreador / Guardião / Espinho / Clareira** |
| Goblin / Orc / Dragão / Mago | **Corrompido / Assombro / Fera-Torta / Xamã** |
| *Macroverso / Deadlights / A Coisa* | **O Além-Céu / As Luzes Mortas / O Faminto (ou Anhangá-Vazio)** |

#### Lista para verificação automática (D6)

> Lida pelos testes de conteúdo (`ESPECIFICACAO_TECNICA.md` §11.4), que bloqueiam qualquer texto do banco ou de `pt-BR.json` com estes termos. **Ao alterar a tabela acima, atualize este bloco.**
> **Formato:** `termo | modo | exceções` — uma entrada por linha; linhas iniciadas por `#` são comentários.
> **Modos:** `word` = palavra inteira, ignora maiúsculas/minúsculas · `word-case` = palavra inteira, diferencia maiúsculas · `phrase` = expressão inteira, ignora maiúsculas · `phrase-case` = expressão inteira, diferencia maiúsculas. Hífen conta como separador de palavra.
> **Exceções:** expressões oficiais separadas por vírgula em que o termo é permitido (ex.: "Dragão" dentro de "Sangue-de-Dragão").

<!-- forbidden-words:begin -->
```text
# Recurso de habilidades
Mana | word |
Chakra | word |
MP | word-case |
Stamina | word |
# Vida e progressão
HP | word-case |
Pontos de Vida | phrase |
XP | word-case |
# Moeda
Gold | word |
Ouro | word |
Moedas | word |
# Consumíveis
Poção | word |
Poções | word |
Elixir | word |
Elixires | word |
# Sistemas
Respec | word |
Resetar | word |
Save Point | phrase |
Checkpoint | word |
NPC | word-case |
NPCs | word-case |
Quest | word |
Quests | word |
# Tema oriental antigo
Ninja | word |
Ninjas | word |
Samurai | word |
Samurais | word |
Kunai | word |
Dojo | word |
# Fantasia genérica
Goblin | word |
Goblins | word |
Orc | word |
Orcs | word |
Dragão | word | Sangue-de-Dragão
Dragões | word |
Mago | word |
Magos | word |
# Direitos autorais / referências externas
Macroverso | word |
Deadlights | word |
A Coisa | phrase-case |
# Fora da lista automática (palavras comuns do português, revisão humana):
# "Energia" (a lore usa "energia incompreensível"), "Experiência".
```
<!-- forbidden-words:end -->

---

## 2. Cosmologia, Céu, Sol, Lua e Tempo

| Conceito | Palavra Oficial | Descrição no Mundo |
|---|---|---|
| **Sol** | **Kuaracy** *(ou Sol-Bravio)* | O sol que rasga a copa alta; durante o dia, mantém os Assombros recuados nas sombras fundas. |
| **Lua** | **Jaci** *(ou Lua-Pálida)* | Quando sobe sobre o igapó, fortalece as zonas perigosas e desperta criaturas noturnas. |
| **Dia / Manhã** | **Hora Clara** / **Abertura** | Período mais seguro para explorar e negociar nas cabanas. |
| **Crepúsculo** | **Boca da Noite** | Transição tensa: a mata silencia de repente antes do anoitecer. |
| **Noite** | **Breu** / **Hora Funda** | Momento em que zonas específicas se tornam letais e missões noturnas acontecem. |
| **O Universo Exterior** | **O Além-Céu** | Dimensão vazia além das estrelas de onde a Entidade caiu na pré-história. |
| **A Queda Pré-Histórica** | **A Rasgadura** | O cataclismo antigo que abriu a cratera no meio da floresta. |
| **O Ciclo de 50 Anos** | **A Colheita** *(ou O Retorno)* | Período de ~1 ano a cada 50 anos em que a Entidade desperta para caçar. |
| **Hibernação da Entidade** | **O Sono Fundo** | Os 49 anos de silêncio sob as raízes da cratera. |
| **As 4 Estações da Mata** | **Cheia** *(águas altas)* · **Vazante** *(águas recuando)* · **Estio** *(seca quente)* · **Tormenta** *(chuva e raio)* | Base simbólica e prática do elemento **Estações**. |
| **Névoa da Entidade** | **Bruma-Fria** | Névoa antinatural que esfria a selva quente e anuncia a proximidade do medo. |

---

## 3. Narrativa, Personagens e Papéis

| Papel | Termo / Nome Provisório | Descrição |
|---|---|---|
| **A Entidade** | **O Faminto** *(apelido popular)* · **Anhangá-Vazio** *(nome antigo)* | O ser cósmico de 50 anos. Ninguém pronuncia seu nome antigo à noite. |
| **Forma Verdadeira** | **As Luzes Mortas** *(ou Fulgor Abissal)* | Luzes alaranjadas/pálidas incompreensíveis que paralisam quem olha diretamente. |
| **O Mestre (Vilão oculto)** | **O Velho da Clareira** *(nome próprio sugerido: **Ancião Kauê** ou **Mestre Juraci**)* | Sobrevivente do primeiro ataque séculos atrás; serve à Entidade em troca da vida eterna. |
| **O Protagonista** | **O Calado** *(ou **O Órfão** — nome próprio a escolher, ex.: **Tainã**, **Cauã**, **Iago**)* | Jovem silencioso que perdeu o pai na infância e busca a mãe desaparecida. |
| **A Mãe** | **Yara** *(ou **Iracema** — provisório)* | Desaparece no início da Colheita; a Entidade usa ecos da voz dela para atormentar o jovem. |
| **Jovens Selecionados** | **Os Escolhidos** *(ou **Marcados**)* | Jovens que nascem com afinidade elemental — caçados cedo pelo Mestre antes que amadureçam. |
| **Antigos Aprendizes Mortos** | **Os Sem-Volta** | Discípulos de ciclos anteriores cujos pertences e corpos aparecem pela floresta. |
| **Guardião de Vila** | **Mestre de Aldeia** / **Pajé** | Líder de cada uma das 5 vilas elementais; ensina a técnica cruzada daquele elemento. |
| **Mercador de Cabana** | **Mascate da Mata** / **Curandeiro** | Dono da cabana de cada zona; vende extratos, equipamentos locais e pergaminhos de reparo. |
| **Vozes / Onomatopeias (P6)** | **Sussurros, Estalos, Rosnados, Suspiros** | Sem dublagem completa: cada NPC tem 2–3 sons curtos característicos ao abrir diálogo. |

---

## 4. Ambientação e Geografia (Mapa e Marcos)

| Termo | Significado no Jogo |
|---|---|
| **Mata-Mãe** | Nome dado ao território inteiro da floresta densa onde o jogo se passa. |
| **Zona 1 — Clareira do Mestre** | Base segura cercada por samaúmas; onde ficam o Mestre e o totem dos 5 caminhos. |
| **Zona 2 — Aldeia da Onça** | Margem de rio e mata fechada; vila do elemento **Animais**. |
| **Zona 3 — Vila dos Espinhos** | Selva fechada de cipós e barrancos; vila do elemento **Flora/Espinhos**. |
| **Zona 4 — Pedreira das Águas** | Serras, grutas e cachoeiras; vila do elemento **Pedra** (palco da virada na M4). |
| **Zona 5 — Igapó das Estações** | Mata alagada, raízes aéreas e névoa; vila do elemento **Estações** (perigosa no Breu). |
| **Zona 6 — Borda dos Antigos** | Cemitério suspenso em árvores e ruínas de pedra; último posto do elemento **Mortos**. |
| **Coração Final — Cratera das Luzes** | Depressão pré-histórica vitrificada no fundo da mata, onde a Entidade hiberna. |
| **Cabana de Troca** | Loja de cada zona (P30), com itens adaptados ao bioma local. |
| **Quadro de Incumbências** | Painel aberto pela tecla J; lista as missões e mostra a história, quem as passou e os objetivos atualizados. |
| **Fogueira de Pedra** | Ponto de **save manual** (P41) espalhado pelo mapa; afasta a Bruma-Fria e recupera Vitalidade e Seiva gradualmente após 5 s parado, até o máximo em 10 s. |
| **Selo de Raiz** | Barreira natural/corrompida que bloqueia zonas ainda fechadas até a missão correspondente liberar (estilo GTA, P6). |
| **Rastro de Medo** | Cena investigável na mata (marca de garra, amuleto quebrado, corpo, eco de voz). |

---

## 5. Cultura, Costumes e Expressões da Floresta

| Termo Cultural | Significado |
|---|---|
| **Âmbar** | Moeda oficial da floresta — pedras de resina antiga usadas em trocas nas cabanas. |
| **Pintura de Jenipapo / Urucum** | Tinta corporal usada para marcar o elemento escolhido e rituais de caça/luto. |
| **Canto do Silêncio** | Costume das aldeias: quando a mata cala de repente (*Boca da Noite*), ninguém chama ninguém pelo nome — pois o Faminto aprende vozes. |
| **Amuleto de Osso-e-Cipó** | Símbolo entregue pelo Mestre aos aprendizes — serve de pista recorrente quando o protagonista o encontra em corpos antigos. |
| **Rito da Muda** | Cerimônia na base que permite refazer a árvore de habilidades (cooldown de 30 min; P24). |
| **Rito das Cinzas** | Rito invocado pelo **Pergaminho das Cinzas** para retornar a uma fogueira de vila conhecida e aberta. |
| **Pacto de Cinza** | Expressão proibida sobre quem troca a própria humanidade por vida longa. |
| **Dádiva de Vila** | Nome dado às habilidades secundárias aprendidas ao ganhar confiança nas vilas de outros elementos. |

---

## 6. Sistema de Combate, Atributos e Habilidades

### Termos de Sistema (HUD e Ficha)
| Mecânica | Palavra Oficial |
|---|---|
| Barra de vida | **Vitalidade** *(ou Sangue)* |
| Barra de recurso das habilidades | **Seiva** *(regenera devagar ou com Extrato)* |
| Tempo de espera (*cooldown*) | **Fôlego** *(ou Recarga)* |
| Atributos distribuíveis (P22) | **Força** *(dano físico)* · **Destreza** *(velocidade/crítico)* · **Vigor** *(vitalidade/defesa)* · **Espírito** *(poder elemental e Seiva)* |
| Nível do personagem | **Grau** *(ou Nível, até 10–15)* |
| Nível de progressão (zonas, equipamentos e ameaças) | **Escalão** *(I–V, alinhado aos Graus 1–2 / 3–4 / 5–6 / 7–8 / 9–15)* |
| Árvore de habilidades (1 de 2) | **Raízes do Caminho** *(bifurcações: galho esquerdo ou direito a cada Grau par, do 2 ao 14 — V61)* |
| Habilidade de efeito permanente, sem uso ativo (vale para todas as habilidades do caminho) | **Habilidade Passiva** *(aprovado pelo dono — V61/D10)* |
| Nó das Raízes que reforça só habilidades específicas do caminho | **Modificador** *(aprovado pelo dono — V61/D10)* |
| Habilidades herdadas de outras vilas | **Dádivas Elementais** |

### Vocabulário de Habilidades por Elemento (5 Classes)

> Os "Exemplos de nomes" são as 5 habilidades de cada classe (raiz e Graus 2 e 4 das *Raízes do Caminho*). Os nós dos Graus 6 a 14 vieram da proposta V53, aprovada pelo dono na V61; os números dessas habilidades ainda são provisórios, os nomes não.

#### 1. Pedra *(Dano em área)*
- **Conceitos-chave:** *rachadura, tremor, laje, basalto, esmagamento, estilhaço, peso.*
- **Exemplos de nomes:** *Pisada de Basalto*, *Fenda da Serra*, *Chuva de Laje*, *Casca de Rocha*, *Ruptura Sísmica*.
- **Nós das *Raízes do Caminho* (V61 — nomes aprovados pelo dono, D8):** Grau 6: *Pisada Funda* · *Pisada Esmagadora* (Modificadores) · Grau 8: *Estouro de Estilhaços* (ativa) · *Basalto Vivo* (Habilidade Passiva) · Grau 10: *Veio Grosso* · *Veio Ligeiro* (Modificadores) · Grau 12: *Rocha Paciente* (Habilidade Passiva) · *Desabamento* (ativa) · Grau 14: *Peso da Serra* · *Serra Inabalável* (Habilidades Passivas).

#### 2. Estações *(Controle)*
- **Conceitos-chave:** *cheia, enxurrada, rajada, estio, bruma, trovão, atoleiro.*
- **Exemplos de nomes:** *Redemoinho de Vazante*, *Névoa Cega*, *Atoleiro da Cheia*, *Vento-Corte*, *Estalo de Tormenta*.
- **Nós das *Raízes do Caminho* (V61 — nomes aprovados pelo dono, D8):** Grau 6: *Atoleiro Fundo* · *Atoleiro Largo* (Modificadores) · Grau 8: *Enxurrada* (ativa) · *Bruma Persistente* (Habilidade Passiva) · Grau 10: *Vazante Forte* · *Vazante Ligeira* (Modificadores) · Grau 12: *Seiva da Cheia* (Habilidade Passiva) · *Grande Cheia* (ativa) · Grau 14: *Olho da Tormenta* · *Roda das Estações* (Habilidades Passivas).

#### 3. Flora / Espinhos *(Atirador — oficial)*
- **Conceitos-chave:** *espinho, zarabatana, cipó, esporo, seiva-ácida, urtiga, semente, timbó.*
- **Exemplos de nomes:** *Rajada de Espinhos*, *Semente-Estalo*, *Dardo de Timbó*, *Chicote de Cipó*, *Chuva de Urtiga*.
- **Nós das *Raízes do Caminho* (V61 — nomes aprovados pelo dono, D8):** Grau 6: *Rajada Cortante* · *Rajada Leve* (Modificadores) · Grau 8: *Espinho de Tucum* (ativa) · *Ponta de Timbó* (Habilidade Passiva) · Grau 10: *Seiva Grudenta* · *Broto Rápido* (Modificadores) · Grau 12: *Seiva Contida* (Habilidade Passiva) · *Disparo de Seiva-Ácida* (ativa) · Grau 14: *Espinho Certeiro* · *Trilha de Espinhos* (Habilidades Passivas).

#### 4. Mortos *(Furtivo)*
- **Conceitos-chave:** *sombra, sussurro, cinza, véu, alma-presa, corte-frio, eco.*
- **Exemplos de nomes:** *Véu de Cinza*, *Lâmina do Sussurro*, *Passo Sem Sombra*, *Marca do Túmulo*, *Eco da Morte*.
- **Nós das *Raízes do Caminho* (V61 — nomes aprovados pelo dono, D8):** Grau 6: *Lâmina Gelada* · *Lâmina Longa* (Modificadores) · Grau 8: *Alma-Presa* (ativa) · *Eco Frio* (Habilidade Passiva) · Grau 10: *Véu Profundo* · *Véu Ligeiro* (Modificadores) · Grau 12: *Fio de Sombra* (Habilidade Passiva) · *Corte-Frio* (ativa) · Grau 14: *Último Sussurro* · *Passo de Breu* (Habilidades Passivas).

#### 5. Animais *(Ágil)*
- **Conceitos-chave:** *bote, garra, salto, voo-rasante, picada, instinto, caçada.*
- **Exemplos de nomes:** *Bote da Onça*, *Rasante de Harpia*, *Esquiva de Serpente*, *Faro de Caçador*, *Salto de Copa*.
- **Nós das *Raízes do Caminho* (V61 — nomes aprovados pelo dono, D8):** Grau 6: *Bote Certeiro* · *Bote Ligeiro* (Modificadores) · Grau 8: *Aperto da Sucuri* (ativa) · *Garras Largas* (Habilidade Passiva) · Grau 10: *Pele de Serpente* · *Faro Ligeiro* (Modificadores) · Grau 12: *Garras Abertas* (Habilidade Passiva) · *Caçada da Ariranha* (ativa) · Grau 14: *Coração de Onça* · *Pele Curtida* (Habilidades Passivas).

---

## 7. Itens, Poções, Ferramentas e Equipamentos

### Inventário e Consumíveis
| Categoria | Nome Oficial | Função |
|---|---|---|
| Mochila (20 espaços) | **Bornal** | Guarda itens empilháveis e equipamentos. |
| Poção de Vida (recupera em 3s) | **Extrato de Sangue-de-Dragão** *(ou **Seiva Rubra**)* | Recupera Vitalidade gradualmente em 3 s (máx. 5 por pilha). |
| Poção de Energia (recupera em 3s) | **Caldo de Guaraná** *(ou **Néctar da Mata**)* | Recupera Seiva gradualmente em 3 s (máx. 5 por pilha). |
| Item de Reparo (P34) | **Pergaminho de Benzedura** *(ou **Resina de Reparo**)* | Comprado nas cabanas para restaurar todos os equipamentos quebrados. |
| Item de viagem | **Pergaminho das Cinzas** | Comprado por 35 Âmbar nas cabanas; uso único para viajar até uma fogueira de vila conhecida e aberta. |

### As 3 Ferramentas (Exploração + Combate; P26)
| Ferramenta | Nome Oficial | Função |
|---|---|---|
| **Item de Fuga** *(M3)* | **Cabaça de Fumaça** *(ou **Pó de Breu**)* | Cria nuvem densa de esporos, quebra perseguição e deixa invisível por 3 s. |
| **Fonte de Luz** *(M6)* | **Lanterna de Copaíba** *(ou **Braseiro de Resina**)* | Ilumina zonas no Breu, revela rastros ocultos e repele a Bruma-Fria da cratera. |
| **Chave Especial** *(M7)* | **Amuleto da Rasgadura** *(ou **Chave de Osso-Pedra**)* | Abre o Selo de Raiz que guarda a entrada da Cratera das Luzes. |

### Os 3 Espaços de Equipamento (P29)
| Slot | Nome Oficial | Exemplos |
|---|---|---|
| **Arma** | **Empunhadura** | *Bordoana de Itaúba*, *Cajado de Tormenta*, *Lâmina de Obsidiana*, *Zarabatana de Tucum*, *Garra de Osso* (iniciais I) · *Malho de Basalto*, *Cajado do Igapó*, *Zarabatana de Paxiúba*, *Adaga de Cinza-Fria*, *Garras de Harpia* (III) · *Lança dos Antigos*, *Cajado-Espinho dos Antigos* (relíquias V) |
| **Roupa** | **Veste / Manto** | *Manto de Fibra*, *Couraça de Couro-de-Jacaré*, *Capa de Folha-Seca* |
| **Acessório** | **Talismã** | *Dente de Onça*, *Pedra de Rio*, *Semente de Samaúma*, *Pluma de Harpia* |

---

## 8. Fauna Natural (Animais da Mata)

*Animais vivos da ambientação, referências para habilidades, sons de floresta e base das formas corrompidas:*

| Animal | Papel no Mundo / Símbolo |
|---|---|
| **Onça-pintada** *(Jaguaretê)* | Símbolo de agilidade e caça silenciosa (Aldeia da Onça). |
| **Harpia** *(Gavião-real)* | Predador das copas altas; referência de ataque aéreo/veloz. |
| **Sucuri** & **Jararaca** | Emboscada em rios e mato fechado; referência de veneno e aperto. |
| **Jacaré-açu** | Armadura natural nos igapós; referência de resistência/couro. |
| **Ariranha** | Caçadora em bando nos rios. |
| **Piranha** | Perigo aquático em trechos de rio. |
| **Urubu-rei** | Acompanha os rastros de morte deixados pela Entidade. |
| **Coruja-rasga-mortalha** | Ave noturna; mau presságio quando canta na Boca da Noite. |
| **Boto** | Lenda dos rios; associado a encantamento e engano na névoa. |
| **Mariposa-olho** & **Vaga-lume-branco** | Insetos noturnos que imitam olhos/luzes — criam falso alarme de terror. |

---

## 9. Bestiário (Monstros, Inimigos e Chefes)

*Alinhado aos 4–5 tipos de inimigo (P37), 5 níveis de escalonamento (P6) e 2 chefes principais + chefe final (P38).*

### Inimigos Comuns (Corrompidos pelo Medo)
| Arquétipo (P37) | Nome Oficial | Visual / Comportamento |
|---|---|---|
| **Comum (corpo a corpo)** | **Vulto-Tocado** *(ou **Caçador Oco**)* | Morador ou criatura tomada pelo pânico; ataca de perto em patrulha. |
| **À distância** | **Cuspidor de Timbó** *(ou **Arqueiro de Breu**)* | Dispara espinhos/seiva corrompida de longe; pune quem fica parado. |
| **Blindado / com escudo** | **Casca-Funda** | Corpo fundido com raiz dura e crosta de pedra; pune ataque frontal, vulnerável nas costas ou a habilidades. |
| **Veloz** | **Fera-Torta** *(Onça/Harpia deformada)* | Avança em botes rápidos e erráticos; exige esquiva e mira precisa. |
| **Variante Noturna (Breu)** | **Eco-Faminto** | Sombra que só surge à noite nas zonas perigosas; imita vozes humanas para atrair o jogador. |

### Chefes e Encontros Especiais (2 Chefes — P38)
| Encontro | Nome Oficial | Descrição |
|---|---|---|
| **Mini-Chefe (M4 — Pedreira)** | **O Eco da Voz** *(Manifestação do Medo)* | Primeira forma física projetada pela Entidade — distorce memórias e ecoa a voz da mãe do protagonista. |
| **Emboscada de Elite (M7 — Borda dos Antigos)** | **Guarda dos Sem-Volta** *(Elite Tier 5)* | Grupo de elite formado pelos 5 arquétipos corrompidos protegendo o selo da cratera. Visual: os mesmos 5 arquétipos em tons de cinza-osso, com olhos em laranja pálido. |
| **Chefe Final — Fase 1 (M8)** | **O Mestre** *(Ancião Kauê — Servo do Ciclo)* | Usa versões corrompidas dos elementos para tentar conter e oferecer o protagonista. |
| **Chefe Final — Fase 2 (M8)** | **Anhangá-Vazio / As Luzes Mortas** | Alterna entre formas nascidas do maior medo do jovem (onça gigante de raízes e sombra · a mãe sem rosto · o homem de manto coberto de amuletos) até expor seu núcleo de luzes incompreensíveis. |

---

## 10. Flora (Árvores, Plantas e Fungos)

### Árvores Monumentais (Cenário e Marcos)
| Árvore | Uso no Mundo |
|---|---|
| **Samaúma** | Árvore gigantesca de raízes tabulares; marca a Clareira do Mestre e pontos sagrados. |
| **Castanheira** | Copa altíssima; domina as zonas de mata fechada. |
| **Itaúba** | Madeira escura e duríssima; usada em armas e pilares antigos. |
| **Copaíba** | Árvore de óleo/resina inflamável — base da **Lanterna de Copaíba** e do **Âmbar**. |
| **Andiroba** | Árvore de óleo amargo usado contra feridas e insetos. |
| **Açaizeiro** & **Buriti** | Palmeiras das margens de rio e áreas alagadas (Aldeia da Onça e Igapó). |
| **Árvore-Oca / Raiz-Morta** | Árvores secas e retorcidas pela presença da Entidade perto da cratera. |

### Plantas, Cipós e Fungos (Coleta, Combate e Atmosfera)
| Planta | Uso no Jogo |
|---|---|
| **Sangue-de-Dragão** | Árvore de seiva vermelha cicatrizante → ingrediente do extrato de vida. |
| **Guaraná** | Fruto energético que lembra um olho aberto → base do caldo de energia (e ótimo símbolo visual!). |
| **Timbó** | Cipó venenoso usado historicamente na pesca → veneno de dardos e inimigos à distância. |
| **Cipó-Titica** | Cipó resistente usado para amarrar equipamentos, cabanas e pontes. |
| **Urucum** & **Jenipapo** | Pigmentos vermelho e preto para marcas rituais e identidade visual das classes. |
| **Vitória-Régia** | Folhas gigantes no Igapó das Estações (plataformas/obstáculos visuais). |
| **Fungo-Bruma** | Cogumelo pálido bioluminescente que cresce onde a Entidade passou. |

---

## 11. Telas, UI e Termos Técnicos In-Game (P43)

*Ordem de produção das 6 telas novas com seus nomes dentro do universo:*

| Ordem (P43) | Tela Técnica | Nome na Interface do Jogo |
|---|---|---|
| **1** | Escolha de classe | **Escolha do Caminho** |
| **2** | Mochila | **Bornal** |
| **3** | Árvore de habilidades | **Raízes do Caminho** |
| **4** | Painel de missões | **Quadro de Incumbências** |
| **5** | Loja | **Cabana de Troca** |
| **6** | Caixa de diálogo | **Fala / Retrato** |

---

## 12. Glossário Rápido para Código e Banco SQLite (Chaves em Inglês)

> **Regra de engenharia:** Todo código C#, nomes de tabelas, colunas, enums e chaves no SQLite são **estritamente em inglês** (ver [`database_schema.sql`](database_schema.sql) e [`DATABASE_DESIGN.md`](DATABASE_DESIGN.md)). Os textos exibidos na tela (UI/diálogos) usam os termos em português deste dicionário.

| Conceito no Jogo (PT-BR) | Chave / Identificador no Código e SQLite (EN) |
|---|---|
| Elementos: Pedra, Estações, Flora, Mortos, Animais | `stone`, `seasons`, `flora`, `dead`, `animals` |
| Zonas: Clareira, Aldeia da Onça, Vila dos Espinhos, Pedreira, Igapó, Borda, Cratera | `master_clearing`, `jaguar_village`, `thorn_village`, `water_quarry`, `season_igapo`, `ancients_edge`, `lights_crater` |
| Recursos: Vitalidade, Seiva, Âmbar | `health`, `sap`, `amber` |
| Atributos: Força, Destreza, Vigor, Espírito | `strength`, `dexterity`, `vitality`, `spirit` |
| Slots de Equipamento: Empunhadura, Veste, Talismã | `weapon`, `outfit`, `talisman` |
| Ferramentas: Cabaça de Fumaça, Lanterna de Copaíba, Amuleto da Rasgadura | `smoke_gourd`, `copaiba_lantern`, `rift_amulet` |
| Consumíveis: Extrato de Sangue-de-Dragão, Caldo de Guaraná, Pergaminho de Benzedura | `dragonblood_extract`, `guarana_broth`, `repair_scroll` |
| Coleta (item colhido, só venda; tipo no Bornal: **Coleta**): Cipó de Timbó | `timbo_vine` |
| Inimigos: Vulto-Tocado, Cuspidor de Timbó, Casca-Funda, Fera-Torta, Eco-Faminto | `touched_shade`, `timbo_spitter`, `deep_bark`, `twisted_beast`, `hungry_echo` |
| Chefes: Eco da Voz, Mestre, Anhangá-Vazio | `voice_echo`, `master_kaue`, `void_anhanga` |
| Moradores nomeados: Kauê, Jaguara, Araçá, Itajubá, Iaraçaba, Moacir, Tupiara | `master_kaue`, `shaman_jaguara`, `guardian_araca`, `elder_itajuba`, `shaman_iaracaba`, `guardian_moacir`, `merchant_tupiara` |
| Empunhaduras iniciais: Bordoana de Itaúba, Cajado de Tormenta, Zarabatana de Tucum, Lâmina de Obsidiana, Garra de Osso | `itauba_club`, `storm_staff`, `tucum_blowgun`, `obsidian_blade`, `bone_claw` |
| Empunhaduras de progressão (III e V): Malho de Basalto, Cajado do Igapó, Zarabatana de Paxiúba, Adaga de Cinza-Fria, Garras de Harpia, Lança dos Antigos, Cajado-Espinho dos Antigos | `basalt_maul`, `igapo_staff`, `paxiuba_blowgun`, `cold_ash_blade`, `harpia_claws`, `ancients_spear`, `ancients_rod` |
