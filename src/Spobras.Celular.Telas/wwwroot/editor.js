// Editor do texto do relatorio (descricao geral / observacoes da vistoria) com o jeito do Word: negrito, italico,
// letra menor e maior, topicos e lista numerada que ligam ou desligam todas as linhas escolhidas, colar com um
// paragrafo por linha (mensagem com marcadores vira titulo e topicos; o primeiro desfazer volta ao texto como veio),
// Enter em topico vazio sai da lista, apagar no comeco do topico tira o marcador e "- " no comeco vira topico.
// O texto vai para o app como HTML; o app guarda so o que aceita. O Desfazer e proprio (o do navegador se perde
// quando o texto e remontado).
const ligados = new WeakMap();
const INVISIVEL = /[\s\u200B]/g;

// ---------------- Linhas: o texto como lista de { tipo: 'p' | 'ul' | 'ol', no } ----------------

function linhas(editor) {
    const lista = [];
    let solto = null; // texto ou negrito direto no editor (sem paragrafo): vira paragrafo
    for (const no of Array.from(editor.childNodes)) {
        const tag = no.nodeType === 1 ? no.tagName : '';
        if (tag === 'UL' || tag === 'OL') {
            solto = null;
            for (const li of Array.from(no.children)) {
                if (li.tagName === 'LI') lista.push({ tipo: tag === 'UL' ? 'ul' : 'ol', no: li });
            }
        } else if (tag === 'P' || tag === 'DIV' || /^H[1-6]$/.test(tag) || tag === 'BLOCKQUOTE') {
            solto = null;
            lista.push({ tipo: 'p', no });
        } else if (tag === 'BR') {
            solto = null;
            lista.push({ tipo: 'p', no: document.createElement('p') });
        } else {
            if (!solto) {
                solto = document.createElement('p');
                lista.push({ tipo: 'p', no: solto, solto: [] });
            }
            lista[lista.length - 1].solto.push(no);
        }
    }
    return lista;
}

function htmlDe(linha) {
    if (linha.html !== undefined) return linha.html;
    if (linha.solto) {
        const p = document.createElement('p');
        linha.solto.forEach(n => p.appendChild(n.cloneNode(true)));
        return p.innerHTML;
    }
    return linha.no.innerHTML;
}

function copia(editor) {
    return linhas(editor).map(l => ({ tipo: l.tipo, html: htmlDe(l) }));
}

function vazia(html) {
    const d = document.createElement('div');
    d.innerHTML = html;
    return d.textContent.replace(INVISIVEL, '').length === 0;
}

// Remonta o editor com as linhas (juntando as de mesmo tipo de lista).
function montar(editor, lista) {
    let html = '', aberta = null;
    for (const l of lista) {
        const conteudo = htmlDe(l);
        const dentro = vazia(conteudo) ? '<br>' : conteudo;
        if (l.tipo === 'p') {
            if (aberta) { html += '</' + aberta + '>'; aberta = null; }
            html += '<p>' + dentro + '</p>';
        } else {
            if (aberta !== l.tipo) {
                if (aberta) html += '</' + aberta + '>';
                html += '<' + l.tipo + '>';
                aberta = l.tipo;
            }
            html += '<li>' + dentro + '</li>';
        }
    }
    if (aberta) html += '</' + aberta + '>';
    editor.innerHTML = html || '<p><br></p>';
}

// ---------------- Cursor: (linha, letras antes) para sobreviver a remontagem ----------------

function noDaLinha(editor, alvo) {
    let n = alvo.nodeType === 1 ? alvo : alvo.parentNode;
    while (n && n !== editor) {
        if (n.tagName === 'LI' && n.parentNode && n.parentNode.parentNode === editor) return n;
        if (n.parentNode === editor && !(n.tagName === 'UL' || n.tagName === 'OL')) return n;
        n = n.parentNode;
    }
    return null;
}

function indiceDe(editor, lista, alvo, offset) {
    if (alvo === editor) {
        // Cursor entre os blocos do proprio editor: a linha do no ao lado.
        const filho = editor.childNodes[Math.max(0, Math.min(offset, editor.childNodes.length) - 1)];
        if (filho) return indiceDe(editor, lista, filho, 0);
    }
    const no = noDaLinha(editor, alvo);
    if (no) {
        const i = lista.findIndex(l => l.no === no);
        if (i >= 0) return i;
        if (no.tagName === 'UL' || no.tagName === 'OL') {
            const j = lista.findIndex(l => l.no.parentNode === no);
            if (j >= 0) return j;
        }
    }
    const i = lista.findIndex(l => l.solto && l.solto.some(s => s === alvo || s.contains(alvo)));
    return i >= 0 ? i : Math.max(0, lista.length - 1);
}

function letrasAntes(container, no, offset) {
    const r = document.createRange();
    r.setStart(container, 0);
    r.setEnd(no, offset);
    return r.toString().length;
}

function cursor(editor) {
    const sel = window.getSelection();
    if (!sel.rangeCount || !editor.contains(sel.anchorNode)) return null;
    const lista = linhas(editor);
    if (!lista.length) return null;
    const r = sel.getRangeAt(0);
    const ini = indiceDe(editor, lista, r.startContainer, r.startOffset), fim = indiceDe(editor, lista, r.endContainer, r.endOffset);
    let a = 0, b = 0;
    try {
        a = lista[ini].solto ? 0 : letrasAntes(lista[ini].no, r.startContainer, r.startOffset);
        b = lista[fim].solto ? 0 : letrasAntes(lista[fim].no, r.endContainer, r.endOffset);
    } catch { /* fora da linha */ }
    return { ini, a, fim, b, vazio: r.collapsed };
}

function ponto(no, letras) {
    const andar = document.createTreeWalker(no, NodeFilter.SHOW_TEXT);
    let t, resta = letras, ultimo = null;
    while ((t = andar.nextNode())) {
        ultimo = t;
        if (resta <= t.length) return [t, resta];
        resta -= t.length;
    }
    return ultimo ? [ultimo, ultimo.length] : [no, 0];
}

function voltarCursor(editor, c) {
    if (!c) return;
    const lista = linhas(editor);
    if (!lista.length) return;
    const li = lista[Math.min(c.ini, lista.length - 1)].no, lf = lista[Math.min(c.fim, lista.length - 1)].no;
    const r = document.createRange();
    const [n1, o1] = ponto(li, c.a);
    r.setStart(n1, o1);
    if (c.vazio) r.collapse(true);
    else {
        const [n2, o2] = ponto(lf, c.b);
        r.setEnd(n2, o2);
    }
    const sel = window.getSelection();
    sel.removeAllRanges();
    sel.addRange(r);
}

function cursorNoFim(editor, indice) {
    const lista = linhas(editor);
    const l = lista[Math.max(0, Math.min(indice, lista.length - 1))];
    if (!l) return;
    const [n, o] = ponto(l.no, Number.MAX_SAFE_INTEGER);
    const r = document.createRange();
    r.setStart(n, n.nodeType === 3 ? o : 0);
    r.collapse(true);
    const sel = window.getSelection();
    sel.removeAllRanges();
    sel.addRange(r);
}

// ---------------- Desfazer proprio ----------------

function guardar(estado, editor, forcar) {
    const agora = Date.now();
    if (!forcar && agora - estado.ultimaFoto < 1200) return; // uma foto por rajada de digitacao
    estado.ultimaFoto = forcar ? 0 : agora;
    const html = editor.innerHTML;
    if (estado.desfazer.length && estado.desfazer[estado.desfazer.length - 1].html === html) return;
    estado.desfazer.push({ html, cursor: cursor(editor) });
    if (estado.desfazer.length > 100) estado.desfazer.shift();
    estado.refazer = [];
}

function voltar(editor, de, para) {
    if (!de.length) return false;
    para.push({ html: editor.innerHTML, cursor: cursor(editor) });
    const foto = de.pop();
    editor.innerHTML = foto.html || '<p><br></p>';
    voltarCursor(editor, foto.cursor);
    return true;
}

// ---------------- Operacoes ----------------

function lerHtml(html) {
    const d = document.createElement('div');
    d.innerHTML = html;
    return copia(d);
}

function textoDe(html) {
    const d = document.createElement('div');
    d.innerHTML = html;
    return d.textContent;
}

// Divide a linha do cursor em antes e depois e poe as novas no meio (a parte vazia some). Devolve onde comecam.
function inserirLinhas(editor, novas) {
    const sel = window.getSelection();
    let lista = copia(editor), onde = lista.length, antes = null, depois = null, tipo = 'p';
    if (sel.rangeCount && editor.contains(sel.anchorNode) && lista.length) {
        const r = sel.getRangeAt(0);
        if (!r.collapsed) r.deleteContents();
        const vivas = linhas(editor);
        onde = indiceDe(editor, vivas, r.startContainer, r.startOffset);
        const atual = vivas[onde];
        tipo = atual.tipo;
        if (!atual.solto) {
            const a = document.createRange();
            a.setStart(atual.no, 0);
            a.setEnd(r.startContainer, r.startOffset);
            const b = document.createRange();
            b.setStart(r.startContainer, r.startOffset);
            b.setEnd(atual.no, atual.no.childNodes.length);
            const da = document.createElement('div'), db = document.createElement('div');
            da.appendChild(a.cloneContents());
            db.appendChild(b.cloneContents());
            antes = da.innerHTML;
            depois = db.innerHTML;
        } else {
            antes = htmlDe(atual);
        }
        lista = copia(editor);
        lista.splice(onde, 1);
    }
    const meio = [];
    if (antes !== null && !vazia(antes)) meio.push({ tipo, html: antes });
    const primeira = onde + meio.length;
    meio.push(...novas);
    if (depois !== null && !vazia(depois)) meio.push({ tipo, html: depois });
    lista.splice(onde, 0, ...meio);
    montar(editor, lista);
    cursorNoFim(editor, primeira + novas.length - 1);
    return primeira;
}

async function colar(editor, estado, texto) {
    let colado = null;
    try {
        colado = await estado.dotnet.invokeMethodAsync('Colar', texto);
    } catch { /* sem o app: regra simples abaixo */ }
    if (!colado) {
        const d = document.createElement('div');
        const ls = texto.split(/\r\n|\r|\n|\u2028|\u2029/).map(s => s.replace(/\s+/g, ' ').trim()).filter(s => s.length);
        colado = { comoVeio: ls.map(l => { d.textContent = l; return '<p>' + d.innerHTML + '</p>'; }).join(''), html: '', viraLista: false };
    }
    const comoVeio = lerHtml(colado.comoVeio);
    if (!comoVeio.length) return;
    guardar(estado, editor, true);
    if (comoVeio.length === 1 && !colado.viraLista) {
        document.execCommand('insertText', false, textoDe(comoVeio[0].html));
        return;
    }
    const inicio = inserirLinhas(editor, comoVeio);
    if (colado.viraLista) {
        guardar(estado, editor, true); // o primeiro Desfazer volta para o texto como veio
        const blocos = lerHtml(colado.html);
        const lista = copia(editor);
        lista.splice(inicio, comoVeio.length, ...blocos);
        montar(editor, lista);
        cursorNoFim(editor, inicio + blocos.length - 1);
    }
}

// Topicos (ou numerada) em todas as linhas escolhidas; se todas ja estao, todas voltam a paragrafo.
function alternarLista(editor, tipo) {
    const c = cursor(editor);
    const lista = copia(editor);
    if (!lista.length) {
        montar(editor, [{ tipo, html: '' }]);
        cursorNoFim(editor, 0);
        return;
    }
    const ini = c ? c.ini : lista.length - 1, fim = c ? c.fim : lista.length - 1;
    const todas = lista.slice(ini, fim + 1).every(l => l.tipo === tipo);
    for (let i = ini; i <= fim; i++) lista[i].tipo = todas ? 'p' : tipo;
    montar(editor, lista);
    voltarCursor(editor, c);
}

function trocarTipoDaLinha(editor, indice, tipo, c) {
    const lista = copia(editor);
    lista[indice].tipo = tipo;
    montar(editor, lista);
    voltarCursor(editor, c);
}

function tamanho(editor, classe) {
    const sel = window.getSelection();
    if (!sel.rangeCount || sel.isCollapsed) return;
    document.execCommand('styleWithCSS', false, false);
    document.execCommand('fontSize', false, '7');
    editor.querySelectorAll('font[size="7"]').forEach(f => {
        const pai = f.parentElement && f.parentElement.tagName === 'SPAN' ? f.parentElement.className : '';
        const atual = /t-maior/.test(pai) ? 't-maior' : /t-menor/.test(pai) ? 't-menor' : '';
        const novo = classe === 't-maior' ? (atual === 't-menor' ? '' : 't-maior') : (atual === 't-maior' ? '' : 't-menor');
        const s = document.createElement('span');
        s.innerHTML = f.innerHTML;
        if (novo) s.className = novo;
        f.replaceWith(s);
    });
}

// ---------------- Ligar ----------------

export function ligar(editor, dotnet, html) {
    editor.innerHTML = html || '';
    try { document.execCommand('defaultParagraphSeparator', false, 'p'); } catch { /* navegador antigo */ }
    const estado = { dotnet, desfazer: [], refazer: [], ultimaFoto: 0, espera: 0 };
    const avisar = () => {
        clearTimeout(estado.espera);
        estado.espera = setTimeout(() => dotnet.invokeMethodAsync('Mudou', editor.innerHTML).catch(() => {}), 400);
    };
    const agora = () => {
        clearTimeout(estado.espera);
        dotnet.invokeMethodAsync('Mudou', editor.innerHTML).catch(() => {});
    };
    estado.agora = agora;

    editor.addEventListener('focus', () => {
        if (editor.textContent.trim().length === 0 && !editor.querySelector('li')) {
            editor.innerHTML = '<p><br></p>';
            cursorNoFim(editor, 0);
        }
    });
    editor.addEventListener('input', () => {
        // Texto digitado direto no editor (sem paragrafo) entra num paragrafo.
        if (Array.from(editor.childNodes).some(n => n.nodeType === 3 && n.textContent.length)) {
            const c = cursor(editor);
            montar(editor, copia(editor));
            voltarCursor(editor, c);
        }
        avisar();
    });
    editor.addEventListener('blur', agora);

    editor.addEventListener('beforeinput', e => {
        const t = e.inputType;
        if (t === 'historyUndo' || t === 'historyRedo') {
            e.preventDefault();
            if (t === 'historyUndo' ? voltar(editor, estado.desfazer, estado.refazer) : voltar(editor, estado.refazer, estado.desfazer)) avisar();
            return;
        }
        if (t === 'insertFromPaste' || t === 'insertFromDrop' || e.isComposing) return; // colar e tratado no paste; nada durante a composicao do teclado
        const c = cursor(editor);
        const linha = c && c.vazio ? linhas(editor)[c.ini] : null;
        const textoDaLinha = linha ? linha.no.textContent.replace(/\u200B/g, '') : '';

        // Shift+Enter: outro paragrafo (no papel nao existe quebra dentro do paragrafo).
        if (t === 'insertLineBreak') {
            e.preventDefault();
            guardar(estado, editor, true);
            document.execCommand('insertParagraph');
            const depois = cursor(editor);
            if (depois && linhas(editor)[depois.ini]?.tipo !== 'p') trocarTipoDaLinha(editor, depois.ini, 'p', depois);
            avisar();
            return;
        }
        // Enter em topico vazio: sai da lista.
        if (t === 'insertParagraph' && linha && linha.tipo !== 'p' && textoDaLinha.trim().length === 0) {
            e.preventDefault();
            guardar(estado, editor, true);
            trocarTipoDaLinha(editor, c.ini, 'p', c);
            avisar();
            return;
        }
        // Apagar no comeco do topico: tira o marcador e a linha fica.
        if (t === 'deleteContentBackward' && linha && linha.tipo !== 'p' && c.a === 0) {
            e.preventDefault();
            guardar(estado, editor, true);
            trocarTipoDaLinha(editor, c.ini, 'p', c);
            avisar();
            return;
        }
        // "- " (ou "* ", "• ") no comeco de um paragrafo vira topico; "1. " ou "1) " vira lista numerada.
        if (t === 'insertText' && e.data === ' ' && linha && linha.tipo === 'p' && c.a === textoDaLinha.length) {
            const tipo = /^[-*•]$/.test(textoDaLinha) ? 'ul' : /^1[.)]$/.test(textoDaLinha) ? 'ol' : null;
            if (tipo) {
                e.preventDefault();
                guardar(estado, editor, true);
                const l = copia(editor);
                l[c.ini] = { tipo, html: '' };
                montar(editor, l);
                cursorNoFim(editor, c.ini);
                avisar();
                return;
            }
        }
        guardar(estado, editor, t !== 'insertText' && t !== 'deleteContentBackward');
    });

    editor.addEventListener('keydown', e => {
        if ((e.ctrlKey || e.metaKey) && e.shiftKey && (e.key === 'L' || e.key === 'l')) {
            e.preventDefault();
            formatar(editor, 'topicos');
        } else if ((e.ctrlKey || e.metaKey) && !e.shiftKey && (e.key === 'z' || e.key === 'Z')) {
            e.preventDefault(); // navegadores que nao mandam historyUndo
            if (voltar(editor, estado.desfazer, estado.refazer)) avisar();
        }
    });

    // Colar: um paragrafo por linha, nunca cor, fonte ou tabela de outro app.
    editor.addEventListener('paste', e => {
        e.preventDefault();
        const texto = (e.clipboardData || window.clipboardData).getData('text/plain');
        colar(editor, estado, texto).then(avisar);
    });
    ligados.set(editor, estado);
}

export function definir(editor, html) {
    if (document.activeElement === editor) return; // nao troca o texto embaixo do dedo
    editor.innerHTML = html || '';
}

export async function formatar(editor, acao, extra) {
    const estado = ligados.get(editor);
    editor.focus();
    if (acao === 'desfazer') {
        if (estado && voltar(editor, estado.desfazer, estado.refazer)) estado.agora();
        return;
    }
    if (acao === 'colar') {
        if (estado && extra) await colar(editor, estado, extra);
        estado?.agora();
        return;
    }
    if (estado) guardar(estado, editor, true);
    switch (acao) {
        case 'negrito': document.execCommand('bold'); break;
        case 'italico': document.execCommand('italic'); break;
        case 'topicos': alternarLista(editor, 'ul'); break;
        case 'numerada': alternarLista(editor, 'ol'); break;
        case 'maior': tamanho(editor, 't-maior'); break;
        case 'menor': tamanho(editor, 't-menor'); break;
        case 'itens': if (extra) inserirLinhas(editor, lerHtml(extra)); break;
        case 'limpar': {
            document.execCommand('removeFormat');
            const sel = window.getSelection();
            editor.querySelectorAll('span.t-maior, span.t-menor').forEach(s => {
                if (sel.containsNode(s, true)) s.replaceWith(...s.childNodes);
            });
            break;
        }
    }
    estado?.agora();
}

// Para os testes: quantos passos de Desfazer existem.
export function passos(editor) {
    return ligados.get(editor)?.desfazer.length ?? 0;
}

export function desligar(editor) {
    ligados.get(editor)?.agora();
    ligados.delete(editor);
}
