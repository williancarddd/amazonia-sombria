# Rascunho da História e Mundo — GDD v1

> **Status:** Versão revisada e consolidada no [`GDD_ESQUELETO.md`](GDD_ESQUELETO.md).
> **Referências:** [`GDD_DICIONARIO.md`](GDD_DICIONARIO.md) · [`GDD_ROTEIRO_MISSOES.md`](GDD_ROTEIRO_MISSOES.md)
> **Identidade:** Folclore amazônico sombrio e épico (tom sério, ritmo inspirado em *God of War*, *Tomb Raider*, *Wolverine*; horror psicológico crescente).

---

## 1. Premissa e Conflito Central

### A Entidade (Ciclo de 50 Anos)
- **Origem:** Um ser cósmico e extradimensional vindo do **Além-Céu**, que caiu na Terra em um evento cataclísmico pré-histórico (*A Rasgadura*) no meio de uma floresta densa (estilo Amazônia), abrindo a **Cratera das Luzes**, hoje engolida pela mata.
- **Forma verdadeira:** Uma energia incompreensível conhecida como **As Luzes Mortas** (também chamada pelos antigos de **Anhangá-Vazio** ou **O Faminto**).
- **Poder principal:** Metamorfoseia-se em qualquer coisa que represente o **maior medo** de suas vítimas. Alimenta-se do medo humano — especialmente de jovens e crianças.
- **Ciclo biológico rígido:** Desperta a cada **50 anos** (*A Colheita*) para caçar por aproximadamente um ano antes de retornar à hibernação (*O Sono Fundo*).
- **Presença no jogo:** O jogador **não vê a forma real** da entidade até o clímax. Durante a campanha, presencia sinais macabros — desaparecimentos, corpos dilacerados, animais corrompidos, alucinações e ecos de vozes das vítimas.

### O Pacto do Mestre (Plot Twist Final)
- Nos primeiros ataques após a chegada da entidade à Terra, ela encontrou um homem comum e iria matá-lo.
- Em desespero, ele **se ofereceu para viver como servo da entidade** em troca de apenas continuar vivo.
- Desde então, o Mestre (**Ancião Kauê**) sobrevive há séculos — virando até figura de **contos antigos** que os mais velhos das aldeias ouvem desde crianças, achando que o manto e o amuleto passavam de geração em geração.
- Seu papel estratégico: as únicas pessoas capazes de destruir a entidade são **jovens nascidos com afinidade aos elementos da natureza** (*Os Escolhidos*). Kauê localiza e recruta esses jovens cedo sob o pretexto de treiná-los — mas seu verdadeiro objetivo é **entregá-los à entidade antes que fiquem fortes o suficiente para matá-la**.

### O Protagonista e a Mãe (Yara)
- **Origem:** Um jovem silencioso (*O Calado*; não fala nos diálogos, P12) que **perdeu o pai ainda criança**.
- **Gatilho da jornada:** No início do novo ciclo de 50 anos, **sua mãe (Yara) desaparece** na mata deixando apenas rastros estranhos. Sem ninguém, ele é acolhido pelo Mestre na Clareira.
- **Desconfiança gradual (sem entregar o twist antes da hora):**
  - Na **M3**, encontra o corpo antigo de um aprendiz com o mesmo *Amuleto de Osso-e-Cipó*.
  - Na **M4**, o **Ancião Itajubá** — que desde criança ouvia os contos antigos dos avós sobre sumiços de 50 em 50 anos — reconhece o amuleto das histórias antigas, plantando a primeira dúvida (ainda parecendo uma tradição antiga que passa de mestre para mestre).
  - Na **M5 e M6**, detalhes acumulam (aprendizes que nunca voltam do Igapó; Kauê desaparece durante o ataque noturno com uma desculpa fria e deixa escapar a cicatriz descrita nos contos antigos).
  - Na **M8**, o jovem encontra um pertence de Yara perto do altar da cratera; Kauê oferece o jovem à entidade, confessa friamente que deixou a mãe ser levada para empurrar o órfão até a Clareira e revela ser **o próprio homem dos contos antigos**, vivo por séculos em troca de alimentar a entidade.
  - **O destino de Yara fica em aberto na v1 (V113):** Kauê admite que a deixou ser levada, mas nenhum texto diz se ela vive. O colar encontrado no altar e a faísca final alimentam a v2.

---

## 2. Os 5 Elementos, Classes e Poderes Cruzados

- **Classe inicial (P16):** Fixa por perfil/save (para jogar com outra classe, cria-se novo perfil).
- **Dádiva de Vila (P2):** Ao ajudar cada uma das 5 vilas elementais, o protagonista aprende 1 habilidade daquele elemento. **Se a vila for do mesmo elemento da sua classe inicial**, o Pajé concede uma **Habilidade de Maestria** exclusiva + **+1 ponto de habilidade**.

| # | Elemento (`db_id`) | Papel (P18) | Fantasia / Combate |
|---|---|---|---|
| 1 | **Pedra** (`stone`) | **Dano em área** | Impactos pesados que racham o chão, golpes explosivos de rocha |
| 2 | **Estações** (`seasons`) | **Controle** | Chuva, vento, seca e névoa — prende, empurra, desacelera e desorienta |
| 3 | **Flora / Espinhos** (`flora`) | **Atirador** | Disparos rápidos e precisos à distância (espinhos, zarabatana, timbó) |
| 4 | **Mortos** (`dead`) | **Furtivo** | Mistura-se às sombras, golpe crítico pelas costas |
| 5 | **Animais** (`animals`) | **Ágil** | Dash felino, saltos, esquivas rápidas e alta mobilidade |

---

## 3. As 6 Zonas da Floresta + Arena Final da Cratera

O mapa é desbloqueado progressivamente por missão (P6). Cada zona possui uma **Cabana de Troca** (P30) e **1 NPC nomeado** (P13):

1. **Clareira do Mestre (`master_clearing`):** Base segura; escolha de classe e missões iniciais.
2. **Aldeia da Onça (`jaguar_village`):** Mata fechada e rio — vila de **Animais**.
3. **Vila dos Espinhos (`thorn_village`):** Selva densa vigiada — vila de **Flora / Espinhos**.
4. **Pedreira das Águas (`water_quarry`):** Serras e cachoeiras — vila de **Pedra** (Mini-chefe M4 + contos antigos de Itajubá).
5. **Igapó das Estações (`season_igapo`):** Mata alagada — vila de **Estações** (perigo ampliado no *Breu*).
6. **Borda dos Antigos (`ancients_edge`):** Cemitério ancestral e ruínas — vila de **Mortos** (emboscada de elite dos *Sem-Volta*).
   - **Arena Final — Cratera das Luzes (`lights_crater`):** Subzona final pré-histórica vitrificada onde a entidade hiberna e acontece o clímax em 2 fases.

---

## 4. Resumo do Arco das 8 Missões (2 Chefes — P38)

- **M1–M3:** Introdução, primeiros rastros macabros, abertura das cabanas, furtividade e descoberta do amuleto corroído.
- **M4 *(Mini-Chefe 1 — O Eco da Voz)*:** Primeiro confronto com uma manifestação de medo (ecoa a voz da mãe) + Itajubá liga o amuleto aos contos antigos que ouvia desde criança.
- **M5–M6:** Escalada da suspeita (Igapó mortal + sumiço suspeito de Kauê no ataque noturno no *Breu* + *Lanterna de Copaíba*).
- **M7:** Emboscada na *Borda dos Antigos* — travessia no *Breu* contra a **Guarda de Elite dos Sem-Volta** (tier 5) para obter o *Amuleto da Rasgadura*.
- **M8 *(Chefe Final em 2 Fases)*:** Pertence de Yara no altar → confissão de Kauê → **Fase 1:** O Mestre (descartado pela entidade ao cair) → **Fase 2:** *Anhangá-Vazio / As Luzes Mortas* → Epílogo sob o nascer de *Kuaracy* com faísca discreta para v2.
