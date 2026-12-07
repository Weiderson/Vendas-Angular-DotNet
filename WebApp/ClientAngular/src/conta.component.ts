import { Component, ElementRef, inject } from '@angular/core';
import { AvisoComponent } from './controles.component';
import { dados, token } from './interface';

type Campo = { nome: string; rotulo: string; tipo: string; completar?: string; somenteLeitura?: boolean; novaSenha?: boolean };
type Conta = { valores?: Record<string, string>; erros?: Record<string, string[]>; status?: string; estadoErro?: boolean };
type Tela = { titulo: string; acao?: string; botao?: string; intro?: string; campos?: Campo[]; links?: [string, string][] };

const voltar: [string, string] = ['Voltar para o login', 'Login'];
const email: Campo = { nome: 'Email', rotulo: 'E-mail', tipo: 'email', completar: 'email' };
const senha: Campo = { nome: 'Password', rotulo: 'Senha', tipo: 'password', completar: 'current-password' };
const telas: Record<string, Tela> = {
  Login: { titulo: 'Entrar', acao: 'Login', botao: 'Entrar', campos: [email, senha],
    links: [['Criar conta', 'Register'], ['Esqueci a senha', 'VerifyEmail'], ['Reenviar confirmação', 'ResendConfirmation']] },
  Register: { titulo: 'Criar conta', acao: 'Register', botao: 'Criar conta', campos: [
    { nome: 'Name', rotulo: 'Nome', tipo: 'text', completar: 'name' }, email,
    { ...senha, completar: 'new-password', novaSenha: true },
    { ...senha, nome: 'ConfirmPassword', rotulo: 'Confirmar senha', completar: 'new-password' }],
    links: [['Já tenho conta', 'Login']] },
  ResendConfirmation: { titulo: 'Reenviar confirmação', intro: 'Informe o e-mail do cadastro.',
    acao: 'ResendConfirmation', botao: 'Enviar novo link', campos: [email], links: [voltar] },
  VerifyEmail: { titulo: 'Recuperar senha', intro: 'Informe seu e-mail para receber o link de recuperação.',
    acao: 'VerifyEmail', botao: 'Enviar link de recuperação', campos: [email], links: [voltar] },
  ChangePassword: { titulo: 'Redefinir senha', acao: 'ChangePassword', botao: 'Salvar nova senha', campos: [
    { ...email, somenteLeitura: true },
    { ...senha, nome: 'NewPassword', rotulo: 'Nova senha', completar: 'new-password', novaSenha: true },
    { ...senha, nome: 'ConfirmNewPassword', rotulo: 'Confirmar nova senha', completar: 'new-password' }], links: [voltar] },
  ConfirmEmail: { titulo: 'Confirmar e-mail', intro: 'Confirme seu endereço de e-mail para entrar.',
    acao: 'ConfirmEmail', botao: 'Confirmar e-mail', links: [['Solicitar um novo link', 'ResendConfirmation']] },
  RegisterConfirmation: { titulo: 'Confirme seu e-mail', intro: 'Abra o link de confirmação para acessar sua conta.',
    links: [['Reenviar confirmação', 'ResendConfirmation'], voltar] },
  AcessoNegado: { titulo: 'Acesso negado', intro: 'Seu perfil não tem permissão para acessar esta área.', links: [voltar] },
};

@Component({ selector: 'app-conta', imports: [AvisoComponent], templateUrl: './conta.component.html' })
export class ContaComponent {
  private readonly host = inject(ElementRef<HTMLElement>).nativeElement;
  protected readonly pagina = this.host.dataset['pagina'] ?? 'Login';
  protected readonly tela = telas[this.pagina] ?? telas['Login'];
  protected readonly config = dados<Conta>(this.host, 'config', {});
  protected readonly icone = ({ Login: 'fa-right-to-bracket', Register: 'fa-user-plus', VerifyEmail: 'fa-key', ResendConfirmation: 'fa-paper-plane' } as Record<string, string>)[this.host.dataset['pagina'] ?? ''] ?? 'fa-envelope';
  protected readonly csrf = token('conta-token');
  protected readonly ocultos = Object.entries(this.config.valores ?? {})
    .filter(([nome]) => !this.tela.campos?.some(campo => campo.nome === nome));
  protected readonly errosGerais = Object.entries(this.config.erros ?? {})
    .filter(([nome]) => !this.tela.campos?.some(campo => campo.nome === nome))
    .flatMap(([, erros]) => erros);
}
