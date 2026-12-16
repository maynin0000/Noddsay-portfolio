using System;
using System.Linq;
using Noddsay.Networking;
using Noddsay.UI.Flow.Services;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Noddsay.UI.Flow.Screens
{
    public sealed class SignupScreen : FlowScreen
    {
        public override FlowScreenId Id => FlowScreenId.Signup;
        public TMP_InputField idInput, nicknameInput, passwordInput, passwordConfirmInput, emailInput;
        public Button checkIdButton, submitButton, loginButton, backButton;
        public TMP_Text idMessage, passwordMessage, passwordConfirmMessage, message;
        public Toggle[] agreements;
        public Color okColor=new Color(.13f,.55f,.3f), badColor=new Color(.78f,.16f,.16f), hintColor=new Color(.42f,.42f,.46f);
        private bool busy;
        private bool GoogleMode => Flow.Auth.GoogleRegistrationRequired;
        protected override void OnBind()
        {
            idInput.gameObject.SetActive(false); checkIdButton.gameObject.SetActive(false); idMessage.gameObject.SetActive(false);
            SetNode("IdLabel",false);
            foreach(var field in new[]{nicknameInput,passwordInput,passwordConfirmInput,emailInput})
            { field.characterLimit=0; field.onValueChanged.AddListener(_=>Validate()); }
            emailInput.contentType=TMP_InputField.ContentType.EmailAddress;
            if(nicknameInput.placeholder is TMP_Text hint) hint.text="2~40자";
            foreach(var t in agreements) t.onValueChanged.AddListener(_=>Validate());
            submitButton.onClick.AddListener(Submit);
            loginButton.onClick.AddListener(()=>Flow.Go(FlowScreenId.Login));
            backButton.onClick.AddListener(()=>Flow.Go(FlowScreenId.Login));
            var emailHint=emailInput.transform.parent.Find("EmailHint")?.GetComponent<TMP_Text>();
            var notice=emailInput.transform.parent.Find("CameraNotice/Text")?.GetComponent<TMP_Text>();
            if(notice) notice.text="카메라 영상은 서버로 보내지 않아요.\n사진은 결과에서 직접 저장할 수 있어요.";
            if(emailHint) emailHint.text="이메일로 로그인해요. 중복 여부는 가입 시 확인해요.";
        }
        private void SetNode(string name,bool active) { var node=emailInput.transform.parent.Find(name); if(node) node.gameObject.SetActive(active); }
        public override void OnEnter()
        {
            busy=false; nicknameInput.text=passwordInput.text=passwordConfirmInput.text="";
            emailInput.text=GoogleMode ? Flow.Auth.GoogleEmail : "";
            emailInput.interactable=!GoogleMode;
            passwordInput.gameObject.SetActive(!GoogleMode); passwordConfirmInput.gameObject.SetActive(!GoogleMode);
            passwordMessage.gameObject.SetActive(!GoogleMode); passwordConfirmMessage.gameObject.SetActive(!GoogleMode);
            SetNode("PasswordLabel",!GoogleMode); SetNode("PasswordConfirmLabel",!GoogleMode);
            foreach(var t in agreements) t.isOn=false;
            message.text=GoogleMode ? "Google 인증 완료. 표시 이름을 입력해 가입하거나 기존 계정으로 로그인해 연결하세요." : "";
            Validate();
        }
        public override void OnExit() { passwordInput.text=passwordConfirmInput.text=""; }
        private bool Validate()
        {
            bool name=AccountInput.DisplayName(nicknameInput.text);
            bool pw=GoogleMode || AccountInput.Password(passwordInput.text);
            bool same=GoogleMode || passwordInput.text==passwordConfirmInput.text;
            bool valid=name && pw && same && AccountInput.Email(emailInput.text) && agreements.All(t=>t.isOn);
            passwordMessage.text="비밀번호 12~128자 (공백도 그대로 사용)";
            passwordMessage.color=pw ? okColor : hintColor;
            passwordConfirmMessage.text=same ? "" : "비밀번호가 달라요";
            passwordConfirmMessage.color=badColor;
            submitButton.interactable=valid && !busy;
            return valid;
        }
        private async void Submit()
        {
            if(busy || !Validate()) return;
            var token=ScreenToken; busy=true; Validate(); message.text="가입하는 중…";
            try
            {
                var result=await Flow.Auth.SignupAsync(new SignupForm {id=emailInput.text.Trim(),email=emailInput.text.Trim(),nickname=nicknameInput.text,password=passwordInput.text},token);
                if(!IsCurrent(token)) return;
                message.text=result.ok ? "" : result.message;
                if(result.ok) { Flow.Match.ResetPicks(); Flow.Go(FlowScreenId.CharacterSelect); }
            }
            catch(OperationCanceledException) { }
            finally { if(IsCurrent(token)) { busy=false; Validate(); } }
        }
    }
}
