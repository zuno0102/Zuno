import 'dart:async';

import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import 'package:zuno/core/constants/app_constants.dart';
import 'package:zuno/core/phone_verification/phone_verifier.dart';
import 'package:zuno/core/phone_verification/phone_verifier_provider.dart';
import 'package:zuno/core/ui_config/ui_config.dart';
import 'package:zuno/core/utils/ui_lookup.dart';
import 'package:zuno/core/utils/validators.dart';
import 'package:zuno/features/auth/domain/entities/phone_check.dart';
import 'package:zuno/features/auth/presentation/providers/auth_notifier.dart';
import 'package:zuno/features/auth/presentation/providers/auth_providers.dart';
import 'package:zuno/features/auth/presentation/providers/phone_check_providers.dart';
import 'package:zuno/features/auth/presentation/widgets/auth_text_field.dart';
import 'package:zuno/features/auth/presentation/widgets/phone_code_entry.dart';
import 'package:zuno/shared/widgets/auth_backdrop.dart';
import 'package:zuno/shared/widgets/auth_card.dart';
import 'package:zuno/shared/widgets/error_banner.dart';
import 'package:zuno/shared/widgets/primary_button.dart';

class RegisterScreen extends ConsumerStatefulWidget {
  const RegisterScreen({super.key});

  @override
  ConsumerState<RegisterScreen> createState() => _RegisterScreenState();
}

class _RegisterScreenState extends ConsumerState<RegisterScreen> {
  final _formKey = GlobalKey<FormState>();
  final _firstNameController = TextEditingController();
  final _lastNameController = TextEditingController();
  final _emailController = TextEditingController();
  final _phoneController = TextEditingController();
  final _passwordController = TextEditingController();
  final _codeController = TextEditingController();
  String _role = AppConstants.selfRegistrableRoles.first;

  /// The code sent for this form; null while the form itself is showing (step 1).
  PhoneCodeSent? _sent;
  bool _isSending = false;
  bool _isVerifying = false;

  /// A problem with the form found when asking for the code (an email or number already taken).
  String? _formError;

  /// The server's answer on the code step (wrong, expired, too many asks).
  String? _codeMessage;

  /// Firebase sends the code itself when the server says so; this hears the phone read it.
  late final PhoneVerifier _verifier = ref.read(phoneVerifierProvider);
  StreamSubscription<String?>? _autoRead;

  @override
  void initState() {
    super.initState();
    _autoRead = _verifier.autoVerified.listen(_readByPhone);
  }

  /// The phone read Firebase's SMS by itself: the code goes in, and the account is made as if typed.
  void _readByPhone(String? code) {
    if (!mounted || !(_sent?.viaFirebase ?? false)) return;
    if (code != null) _codeController.text = code;
    _verify(readByPhone: true);
  }

  @override
  void dispose() {
    _autoRead?.cancel();
    _verifier.reset();
    _codeController.dispose();
    _firstNameController.dispose();
    _lastNameController.dispose();
    _emailController.dispose();
    _phoneController.dispose();
    _passwordController.dispose();
    super.dispose();
  }

  String? get _email => _emailController.text.trim().isEmpty
      ? null
      : _emailController.text.trim();

  String get _phone => Validators.indianMobileDigits(_phoneController.text)!;

  /// Step 1: the server checks the form and sends the code. With its check off (or an older
  /// server) there is no code, and the account is made straight away as before.
  Future<void> _submit() async {
    FocusScope.of(context).unfocus();
    if (!_formKey.currentState!.validate()) {
      return;
    }
    setState(() {
      _isSending = true;
      _formError = null;
    });
    final PhoneCodeSent sent;
    try {
      sent = await _sendCode();
    } catch (e) {
      if (mounted) {
        setState(() {
          _isSending = false;
          _formError = e.toString();
        });
      }
      return;
    }
    if (!mounted) return;
    setState(() => _isSending = false);

    if (!sent.required) {
      await ref
          .read(authProvider.notifier)
          .register(
            email: _email,
            phoneNumber: _phone,
            password: _passwordController.text,
            firstName: _firstNameController.text.trim(),
            lastName: _lastNameController.text.trim(),
            role: _role,
          );
      return;
    }

    _codeController.clear();
    if (sent.viaFirebase) {
      setState(() => _isSending = true);
      final started = await _sendByFirebase(sent);
      if (!mounted) return;
      setState(() => _isSending = false);
      if (started == null) return;
      setState(() {
        _sent = started;
        _codeMessage = null;
      });
      return;
    }
    setState(() {
      _sent = sent;
      _codeMessage = null;
    });
  }

  /// Asks Firebase for the code the server left to it; null (with the reason on the form) when it
  /// could not be sent.
  Future<PhoneCodeSent?> _sendByFirebase(
    PhoneCodeSent sent, {
    bool resend = false,
  }) async {
    try {
      await _verifier.send(sent.phone, resend: resend);
      return sent.restarted(
        sent.resendInSeconds > 0 ? sent.resendInSeconds : firebaseResendSeconds,
      );
    } on PhoneVerificationException catch (e) {
      if (mounted) {
        setState(() {
          if (resend) {
            _codeMessage = e.message;
          } else {
            _formError = e.message;
          }
        });
      }
      return null;
    }
  }

  Future<PhoneCodeSent> _sendCode() => ref
      .read(phoneCheckRepositoryProvider)
      .sendSignUpCode(
        email: _email,
        phoneNumber: _phone,
        password: _passwordController.text,
        firstName: _firstNameController.text.trim(),
        lastName: _lastNameController.text.trim(),
        role: _role,
      );

  Future<void> _resend() async {
    setState(() {
      _isSending = true;
      _codeMessage = null;
    });
    try {
      final current = _sent;
      if (current != null && current.viaFirebase) {
        final again = await _sendByFirebase(current, resend: true);
        if (!mounted || again == null) return;
        _codeController.clear();
        setState(() => _sent = again);
        return;
      }
      final sent = await _sendCode();
      if (!mounted) return;
      _codeController.clear();
      setState(() => _sent = sent);
    } catch (e) {
      if (mounted) setState(() => _codeMessage = e.toString());
    } finally {
      if (mounted) setState(() => _isSending = false);
    }
  }

  /// Step 2: the account is made with the code. The login is saved, then the session is read
  /// again, which signs the person in exactly as opening the app would.
  Future<void> _verify({bool readByPhone = false}) async {
    if (_isVerifying) return;
    final code = _codeController.text.trim();
    if (code.isEmpty && !readByPhone) {
      setState(() => _codeMessage = 'Enter the code we sent.');
      return;
    }
    FocusScope.of(context).unfocus();
    setState(() {
      _isVerifying = true;
      _codeMessage = null;
    });
    try {
      // Firebase sent it: Firebase checks the code, and its proof goes to the server instead.
      final firebaseIdToken = (_sent?.viaFirebase ?? false)
          ? await _verifier.confirm(code)
          : null;
      await ref
          .read(authRepositoryProvider)
          .register(
            email: _email,
            phoneNumber: _phone,
            password: _passwordController.text,
            firstName: _firstNameController.text.trim(),
            lastName: _lastNameController.text.trim(),
            role: _role,
            phoneCode: firebaseIdToken == null ? code : null,
            firebaseIdToken: firebaseIdToken,
          );
      ref.invalidate(authProvider);
    } catch (e) {
      if (mounted) setState(() => _codeMessage = e.toString());
    } finally {
      if (mounted) setState(() => _isVerifying = false);
    }
  }

  /// Back to the form, with everything still filled in.
  void _changeNumber() {
    _verifier.reset();
    setState(() {
      _sent = null;
      _codeMessage = null;
    });
  }

  Widget _codeStep(ThemeData theme, PhoneCodeSent sent) => Column(
    crossAxisAlignment: CrossAxisAlignment.stretch,
    children: [
      Row(
        children: [
          IconButton(
            onPressed: _changeNumber,
            tooltip: 'Back to your details',
            icon: const Icon(Icons.arrow_back),
          ),
          const SizedBox(width: 4),
          Expanded(
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Text(
                  'Verify your mobile',
                  style: theme.textTheme.headlineSmall,
                ),
                Text(
                  'Step 2 of 2',
                  style: theme.textTheme.bodySmall?.copyWith(
                    color: theme.colorScheme.onSurfaceVariant,
                  ),
                ),
              ],
            ),
          ),
        ],
      ),
      const SizedBox(height: 16),
      PhoneCodeEntry(
        sent: sent,
        controller: _codeController,
        verifyLabel: 'Verify and create account',
        onVerify: _verify,
        onResend: _resend,
        message: _codeMessage,
        isVerifying: _isVerifying,
        isResending: _isSending,
        onChanged: () {
          if (_codeMessage != null) setState(() => _codeMessage = null);
        },
      ),
      Center(
        child: TextButton(
          key: const ValueKey('phone-change-number'),
          onPressed: _changeNumber,
          child: const Text('Change number'),
        ),
      ),
    ],
  );

  @override
  Widget build(BuildContext context) {
    final authState = ref.watch(authProvider);
    final isLoading = authState.isLoading;
    final errorMessage =
        _formError ?? (authState.hasError ? authState.error.toString() : null);
    final theme = Theme.of(context);

    return Scaffold(
      body: AuthBackdrop(
        child: Center(
          child: SingleChildScrollView(
            padding: const EdgeInsets.fromLTRB(20, 20, 20, 32),
            child: ConstrainedBox(
              constraints: const BoxConstraints(maxWidth: 420),
              child: AuthCard(
                child: _sent != null
                    ? _codeStep(theme, _sent!)
                    : Form(
                        key: _formKey,
                        child: Column(
                          crossAxisAlignment: CrossAxisAlignment.start,
                          children: [
                            Row(
                              children: [
                                IconButton(
                                  onPressed: () => context.pop(),
                                  tooltip: 'Back to sign in',
                                  icon: const Icon(Icons.arrow_back),
                                ),
                                const SizedBox(width: 4),
                                Expanded(
                                  child: Text(
                                    'Create your account',
                                    style: theme.textTheme.headlineSmall,
                                  ),
                                ),
                              ],
                            ),
                            const SizedBox(height: 4),
                            Text(
                              'Pick how you will use Zuno, then fill in your details.',
                              style: theme.textTheme.bodyMedium?.copyWith(
                                color: theme.colorScheme.onSurfaceVariant,
                              ),
                            ),
                            const SizedBox(height: 18),
                            if (errorMessage != null) ...[
                              ErrorBanner(message: errorMessage),
                              const SizedBox(height: 16),
                            ],
                            Text(
                              'I am joining as',
                              style: theme.textTheme.labelLarge,
                            ),
                            const SizedBox(height: 8),
                            // No tick on the chosen role: the fill already says which one it is, and
                            // the tick took enough room to break "Business" over two lines on a phone.
                            // Full width, like the fields below it.
                            SizedBox(
                              width: double.infinity,
                              child: SegmentedButton<String>(
                                showSelectedIcon: false,
                                segments: AppConstants.selfRegistrableRoles
                                    .map(
                                      (role) => ButtonSegment(
                                        value: role,
                                        label: Text(
                                          UiConfig.current
                                                  .own('RegisterRole', role)
                                                  ?.label ??
                                              role,
                                          maxLines: 1,
                                          softWrap: false,
                                          overflow: TextOverflow.fade,
                                        ),
                                      ),
                                    )
                                    .toList(),
                                selected: {_role},
                                onSelectionChanged: (selection) =>
                                    setState(() => _role = selection.first),
                              ),
                            ),
                            const SizedBox(height: 16),
                            Row(
                              crossAxisAlignment: CrossAxisAlignment.start,
                              children: [
                                Expanded(
                                  child: AuthTextField(
                                    hint: 'First name',
                                    controller: _firstNameController,
                                    prefixIcon: Icons.person_outline,
                                    textInputAction: TextInputAction.next,
                                    validator: (v) => Validators.name(
                                      v,
                                      fieldLabel: 'First name',
                                    ),
                                  ),
                                ),
                                const SizedBox(width: 10),
                                Expanded(
                                  child: AuthTextField(
                                    hint: 'Last name',
                                    controller: _lastNameController,
                                    textInputAction: TextInputAction.next,
                                    validator: (v) => Validators.name(
                                      v,
                                      fieldLabel: 'Last name',
                                    ),
                                  ),
                                ),
                              ],
                            ),
                            const SizedBox(height: 12),
                            AuthTextField(
                              hint: 'Mail id',
                              controller: _emailController,
                              keyboardType: TextInputType.emailAddress,
                              textInputAction: TextInputAction.next,
                              prefixIcon: Icons.mail_outline,
                              validator: (v) => (v == null || v.isEmpty)
                                  ? null
                                  : Validators.email(v),
                            ),
                            const SizedBox(height: 12),
                            AuthTextField(
                              hint: 'Mobile number',
                              controller: _phoneController,
                              keyboardType: TextInputType.phone,
                              textInputAction: TextInputAction.next,
                              prefixIcon: Icons.phone_outlined,
                              validator: (v) => Validators.requiredIndianMobile(
                                v,
                                missing: 'Mobile number is required.',
                              ),
                            ),
                            const SizedBox(height: 12),
                            AuthTextField(
                              hint: 'Password',
                              controller: _passwordController,
                              obscureText: true,
                              textInputAction: TextInputAction.done,
                              prefixIcon: Icons.lock_outline,
                              validator: Validators.password,
                            ),
                            const SizedBox(height: 22),
                            PrimaryButton(
                              label: 'Sign up',
                              onPressed: _submit,
                              isLoading: isLoading || _isSending,
                            ),
                            const SizedBox(height: 16),
                            Center(
                              // A real button, so the tap target is finger-sized, not just the word.
                              child: Wrap(
                                alignment: WrapAlignment.center,
                                crossAxisAlignment: WrapCrossAlignment.center,
                                children: [
                                  Text(
                                    'Already have an account? ',
                                    style: theme.textTheme.bodyMedium?.copyWith(
                                      color: theme.colorScheme.onSurfaceVariant,
                                    ),
                                  ),
                                  TextButton(
                                    onPressed: () => context.pop(),
                                    child: const Text('Sign in'),
                                  ),
                                ],
                              ),
                            ),
                          ],
                        ),
                      ),
              ),
            ),
          ),
        ),
      ),
    );
  }
}
