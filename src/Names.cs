// Nomes mostrados nas listas. Só rótulos: não afetam a leitura nem a gravação.
using System.Collections.Generic;
using System.Linq;

namespace Sma2Editor
{
    public static class Names
    {
        static readonly string[] Sprites = (
"Koopa verde sem casco|Koopa vermelho sem casco|Koopa azul sem casco|Koopa amarelo sem casco|Koopa verde|Koopa vermelho|Koopa azul|Koopa amarelo|Parakoopa verde voando à esquerda|Parakoopa verde pulando|Parakoopa vermelho vertical|Parakoopa vermelho horizontal|Parakoopa amarelo|Bob-omb|Fechadura|Goomba|" +
"Goomba com asas|Buzzy Beetle|(sem uso)|Spiny|Spiny caindo|Peixe horizontal|Peixe vertical|Peixe voador|Peixe que pula|Mensagem da 1ª fase|Planta Piranha clássica|Bola de futebol|Bullet Bill|Chama saltitante|Lakitu|Magikoopa|" +
"Magia do Magikoopa|Moeda móvel|Koopa verde na grade (vertical)|Koopa vermelho na grade (vertical)|Koopa verde na grade (horizontal)|Koopa vermelho na grade (horizontal)|Thwomp|Thwimp|Big Boo|Koopaling|Planta Piranha invertida|Raio do Sumo Bro|Ovo de Yoshi|Yoshi bebê verde|Spike Top|Trampolim|" +
"Dry Bones que joga ossos|Bony Beetle|Dry Bones|Podoboo (bolha de lava)|Bola de fogo de chefe|Yoshi verde|(sem uso)|Boo|Eerie|Eerie em onda|Urchin fixo|Urchin de parede a parede|Urchin que contorna|Rip Van Fish|P-Switch|Para-Goomba|" +
"Para-Bomb|Golfinho de salto longo|Golfinho de vai e vem|Golfinho vertical|Torpedo Ted|Moedas direcionais|Chuck cavador|Peixe nadador e saltador|Pedra do Chuck|Cano que cresce|Orbe de fim de fase|Lakitu do cano|Bloco explosivo|Monty Mole do chão|Monty Mole da parede|Piranha saltadora|" +
"Piranha saltadora com fogo|Ninji|Buraco móvel (casa fantasma)|Bloco de arremesso|Porta da grade|Plataforma xadrez horizontal|Pedra voadora horizontal|Plataforma xadrez vertical|Pedra voadora vertical|Ponte de blocos horiz./vert.|Ponte de blocos horizontal|Plataforma marrom na água|Plataforma xadrez na água|Plataforma laranja na água|Plataforma laranja voadora|Plataforma na corrente|" +
"Interruptor de palácio|Caveiras flutuantes|Plataforma marrom em trilho|Plataforma xadrez em trilho|Corda em trilho|Serra em trilho|Serra invertida em trilho|Triturador em trilho|Fuzzy em trilho|(sem uso)|Nuvem do jogo de moedas|Trampolim de parede (esq.)|Trampolim de parede (dir.)|Bloco sólido invisível|Dino Rhino|Dino Torch|" +
"Pokey|Super Koopa capa vermelha|Super Koopa capa amarela|Super Koopa no chão|Cogumelo|Flor de fogo|Estrela|Pena|Vida extra|Broto de vinha|Fogos|Fita de chegada|Princesa Peach|Balão|Moeda vermelha voadora|Vida dourada voadora|" +
"Chave|Item que muda|Jogo bônus|Bloco ? voador (esquerda)|Bloco ? voador (vai e vem)|(sem uso)|Wiggler|Nuvem do Lakitu|Gaiola com asas|Esmagador da camada 3|Pássaro da casa do Yoshi|Fumaça da casa do Yoshi|Saída lateral|Saída da casa fantasma|Buraco de transporte|Plataformas de balança|" +
"Bolha verde gigante|Chuck corredor|Chuck que se divide|Chuck saltador|Chuck do apito|Chuck que bate palma|Chuck (sem uso)|Chuck chutador|Chuck arremessador|Volcano Lotus|Sumo Bro|Hammer Bro|Plataforma do Hammer Bro|Bolha com inimigo|Bola com corrente|Banzai Bill|" +
"Batalha do Bowser|Bola de boliche do Bowser|Mecha-Koopa|Plataforma cinza na corrente|Bola de espinhos flutuante|Sparky / Fuzzy de parede|Hothead|Bola do Iggy|Blargg|Reznor|Fishbone|Rex|Estaca de madeira para baixo|Estaca de madeira para cima|Fishin' Boo|Bloco Boo|" +
"Fila de Boos|Bloco criador/devorador|Estalactite|Fogo da estátua|Triturador do chão|Bola de fogo que afunda|Bola de fogo que ricocheteia|Elevador cenoura (dir.)|Elevador cenoura (esq.)|Caixa de mensagem|Elevador com tempo|Bloco móvel do castelo|Estátua do Bowser|Koopa deslizando|Swooper|Mega Mole|" +
"Plataforma cinza na lava|Blocos cinza voadores|Blurp|Porcu-Puffer|Plataforma cinza que cai|Chefe Big Boo|Holofote (sala escura)|Cogumelo invisível|Bloco ? vermelho do holofote|Contador de moedas / pássaros|Moeda da Peach (dragão)|Moeda da Peach atrás da grade|Canhão de Bullet Bill|Lançador de Torpedo Ted|Gerador de Eerie|Gerador de Para-Goomba|Gerador de Para-Bomb|Gerador de Para-Goomba/Bomb|Gerador de golfinho (esq.)|" +
"Gerador de golfinho (dir.)|Gerador de peixe|Desliga gerador 2|Gerador de Super Koopa|Gerador de bolhas|Gerador de Bullet Bill|Gerador de Bullet Bill múltiplo|Gerador de Bullet Bill diagonal|Gerador de fogo da estátua|Desliga geradores|Casco verde|Casco vermelho|Casco azul|Casco amarelo|Grupo de 5 Eeries|Parakoopa verde (grupo)|" +
"3 plataformas na corrente|Teto de Boos|Anel de Boos anti-horário|Anel de Boos horário|Teto de Swoopers|Boos que somem|Velas do fundo|Rolagem automática especial|Rolagem automática|Camada 2 esmaga|Camada 2 rola|Comando de rolagem EE|Comando de rolagem EF|Camada 2 cai|(sem uso)|Camada 2 anda de lado|Comando de rolagem F3|Comando de rolagem F4|Camada 2 com ON/OFF|Rolagem automática da fase|Fundo rolando rápido|Camada 2 sobe/desce ao tocar").Split('|');

        static readonly string[] Standard = ("|Água azul|Blocos invisíveis de moeda|Blocos-nota invisíveis|Moedas do P-Switch|Moedas|Terra atravessável|Água (outra cor)|Blocos-nota|Blocos giratórios|Blocos ? com moeda|Blocos de arremesso|Plantas Piranha pretas|Blocos de cimento|Blocos marrons|Canos verticais|" +
"Canos horizontais|Canhão de Bullet Bill|Rampas|Bordas de chão|Chão|Ponto médio / chegada|Moedas roxas|Corda / nuvens|Superfície da água|Superfície da água parada|Superfície da lava|Borda superior da grade|Ponte de rosquinhas|Borda inferior da grade|Lateral da grade|Cano / tronco vertical fino|" +
"Cano / tronco horizontal fino|Chão muito longo").Split('|');

        static readonly Dictionary<int, string> Extended = new Dictionary<int, string> {
            {0x14,"Canto interno do chão"},{0x18,"Lua de 3 vidas"},{0x19,"Vida invisível 1"},{0x1A,"Vida invisível 2"},{0x1B,"Vida invisível 3"},{0x1C,"Vida invisível 4"},
            {0x29,"Bloco giratório com pena"},{0x2A,"Bloco giratório com estrela"},{0x2B,"Bloco giratório: estrela / vinha / vida"},{0x2D,"Bloco giratório com várias moedas"},
            {0x30,"Bloco ? com flor de fogo"},{0x31,"Bloco ? com pena"},{0x3C,"Canto interno do chão"},{0x3E,"Canto interno do chão"},{0x3F,"Canto interno do chão"},{0x41,"Moeda da Peach (dragão)"},
            {0x46,"Fita do ponto médio"},{0x47,"Porta"},{0x4A,"Portão da grade"},{0x4D,"Trilho: curva grande"},{0x4E,"Trilho: curva grande"},{0x4F,"Trilho: curva grande"},{0x50,"Trilho: curva grande"},
            {0x51,"Trilho: curva pequena"},{0x52,"Trilho: curva pequena"},{0x53,"Trilho: curva pequena"},{0x54,"Trilho: curva pequena"},{0x55,"Trilho: ponta horizontal"},
            {0x57,"Canto do bônus"},{0x58,"Canto do bônus"},{0x59,"Canto do bônus"},{0x5A,"Canto do bônus"},{0x86,"Placa de seta"},{0x87,"Bloco ! verde"},{0x8E,"Bloco ! amarelo"},{0x90,"Porta do chefe"} };
        // blocos em que metade do tamanho é, na verdade, o tipo
        static readonly Dictionary<int, string> Variants = new Dictionary<int, string> {
            {0x0F0,"Cano para cima, sem entrada"},{0x0F1,"Cano para cima, com entrada"},{0x0F3,"Cano para baixo, sem entrada"},{0x101,"Cano à esquerda, com entrada"},{0x102,"Cano à direita, sem entrada"},
            {0x133,"Parede esquerda com topo"},{0x134,"Parede esquerda"},{0x135,"Parede direita com topo"},{0x136,"Parede direita"},{0x137,"Borda esquerda atravessável"},{0x138,"Borda direita atravessável"},
            {0x150,"Ponto médio"},{0x151,"Chegada"},{0x171,"Nuvens"},{0x1E0,"Grade: lado esquerdo"},{0x1E1,"Grade: lado direito"} };

        public static string Sprite(int id)
        {
            return Lang.T(id < Sprites.Length ? Sprites[id] : LevelSprite.HasParam(id) ? "Comando de câmera (com parâmetro)" : "Comando de câmera");
        }
        public static bool Unused(int id) { return id < Sprites.Length && Sprites[id] == "(sem uso)"; }
        public static string Object(int num, int size)
        {
            string s;
            if (num == 0) return Extended.TryGetValue(size, out s) ? Lang.T(s) : Lang.T("Bloco especial");
            if (LevelObject.IsDirect(num)) return Lang.T("Bloco avulso, trazido pelo transplante");
            int kinds = LevelObject.KindBits(num);
            if (kinds != 0)
            {
                int k = kinds == 1 ? size & 15 : size >> 4;
                return Variants.TryGetValue(num << 4 | k, out s) ? Lang.T(s) : Lang.T("{0} (tipo {1})", Lang.T(Standard[num]), k.ToString("X"));
            }
            if (num < Standard.Length) return Lang.T(Standard[num]);
            return Lang.T(num >= 0x2E ? "Próprio do tileset" : "Bloco comum");
        }

        static string[] List(string s) { return s.Split('|').Select(q => Lang.T(q)).ToArray(); }
        public static string[] Musics { get { return List("Terra|Caverna|Céu|Castelo|Casa fantasma|Água|Chefe|Bônus|Palácio dos interruptores|Bowser|Mapa: Yoshi's Island (extra)|Mapa: Star World (extra)|Mapa: Special (extra)|Mapa: Floresta (extra)|Mapa: Vanilla Dome (extra)|Mapa: Vale do Bowser (extra)"); } }
        public static string[] Times { get { return List("Sem tempo|200|300|400"); } }
        public static string[] Tilesets { get { return List("Campo 1|Castelo 1|Cordas e cogumelos 1|Caverna 1|Palácio dos interruptores|Casa fantasma 1|Cordas e cogumelos 2|Campo 2|Cordas e cogumelos 3|Caverna 2|Caverna 3|Caverna 4|Nuvens / floresta|Casa fantasma 2|Caverna 5"); } }
        public static string[] SpriteSets { get { return List("Floresta|Castelo|Cogumelos|Caverna|Água|Pokey|Caverna 2|Casa fantasma|Banzai Bill|Casa do Yoshi|Dino-Rhino|Palácio|Mecha-Koopa|Wendy / Lemmy|Ninji|Especial"); } }
        public static string[] BackPalettes { get { return List("Verde|Azul|Bege|Marrom|Roxo|Cinza escuro|Marrom escuro|Verde padrão"); } }
        public static string[] BackColors { get { return List("Bege|Verde claro|Azul|Preto|Verde escuro|Azul escuro|Azul claro|Branco"); } }
        public static string[] Backgrounds { get { return List("Montanhas de Yoshi's Island|Água|Nuvens baixas|Nuvens altas|Montanhas baixas|Chocolate|Castelo 1|Montanhas altas|Palácio|Noite estrelada|Montanhas beta|Vazio|Castelo 2|Caverna|Floresta|Casa fantasma|Navio afundado|Castelo 3"); } }
        public static string[] Layer3 { get { return List("Nenhuma|Maré que sobe e desce|Água parada|Própria do tileset (névoa, grade...)"); } }
        public static string[] Animations { get { return List("Parado / andando para a direita|Andando para a esquerda|Caindo|Saindo de cano para baixo|Saindo de cano para cima|Saindo de porta|Chegando voando|Transporte"); } }
        public static string Mode(int m)
        {
            bool vertical = m == 3 || m == 4 || m == 7 || m == 8 || m == 10, boss = m == 9 || m == 11 || m == 16;
            return Lang.T(boss ? "Luta de chefe" : vertical ? "Vertical" : "Horizontal") + (Level.ModeHasObjects2(m) && !boss ? Lang.T(m <= 8 && m % 2 == 0 || m == 31 ? ", camada 2 com colisão" : ", camada 2 sem colisão") : "") + (m == 12 || m == 13 || m == 17 ? Lang.T(", fundo escuro") : m == 14 ? Lang.T(", fundo na frente") : m >= 30 ? Lang.T(", translúcida") : "");
        }
    }
}
