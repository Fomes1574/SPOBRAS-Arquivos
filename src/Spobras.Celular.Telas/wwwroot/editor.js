// Editor do texto do relatorio (descricao geral / observacoes da vistoria): negrito, italico, letra menor e maior,
// topicos, lista numerada e limpar formatacao. O texto vai para o app como HTML; o app guarda so o que aceita.
const ligados = new WeakMap();

export function ligar(editor, dotnet, html) {
    editor.innerHTML = html || '';
    let espera;
    const avisar = () => {
        clearTimeout(espera);
        espera = setTimeout(() => dotnet.invokeMethodAsync('Mudou', editor.innerHTML).catch(() => {}), 400);
    };
    const agora = () => {
        clearTimeout(espera);
        dotnet.invokeMethodAsync('Mudou', editor.innerHTML).catch(() => {});
    };
    editor.addEventListener('input', avisar);
    editor.addEventListener('blur', agora);
    // Colar: so o texto (cores e fontes de outro app nao entram).
    editor.addEventListener('paste', e => {
        e.preventDefault();
        const texto = (e.clipboardData || window.clipboardData).getData('text/plain');
        document.execCommand('insertText', false, texto);
    });
    ligados.set(editor, { agora });
}

export function definir(editor, html) {
    if (document.activeElement === editor) return; // nao troca o texto embaixo do dedo
    editor.innerHTML = html || '';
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

export function formatar(editor, acao) {
    editor.focus();
    switch (acao) {
        case 'negrito': document.execCommand('bold'); break;
        case 'italico': document.execCommand('italic'); break;
        case 'topicos': document.execCommand('insertUnorderedList'); break;
        case 'numerada': document.execCommand('insertOrderedList'); break;
        case 'maior': tamanho(editor, 't-maior'); break;
        case 'menor': tamanho(editor, 't-menor'); break;
        case 'limpar': {
            document.execCommand('removeFormat');
            const sel = window.getSelection();
            editor.querySelectorAll('span.t-maior, span.t-menor').forEach(s => {
                if (sel.containsNode(s, true)) s.replaceWith(...s.childNodes);
            });
            break;
        }
    }
    ligados.get(editor)?.agora();
}

export function desligar(editor) {
    ligados.get(editor)?.agora();
    ligados.delete(editor);
}
