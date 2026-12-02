import 'dart:typed_data';

import 'package:dio/dio.dart';
import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:shared_preferences/shared_preferences.dart';
import 'package:zuno/core/error/app_exceptions.dart';
import 'package:zuno/core/phone_verification/phone_verifier.dart';
import 'package:zuno/core/phone_verification/phone_verifier_provider.dart';
import 'package:zuno/features/auth/data/datasources/phone_check_remote_datasource.dart';
import 'package:zuno/features/auth/data/models/register_request_model.dart';
import 'package:zuno/features/auth/domain/entities/auth_tokens.dart';
import 'package:zuno/features/auth/domain/entities/phone_check.dart';
import 'package:zuno/features/auth/domain/entities/user.dart';
import 'package:zuno/features/auth/domain/repositories/auth_repository.dart';
import 'package:zuno/features/auth/domain/repositories/phone_check_repository.dart';
import 'package:zuno/features/auth/presentation/providers/auth_notifier.dart';
import 'package:zuno/features/auth/presentation/providers/auth_providers.dart';
import 'package:zuno/features/auth/presentation/providers/auth_state.dart';
import 'package:zuno/features/auth/presentation/providers/phone_check_providers.dart';
import 'package:zuno/features/auth/presentation/screens/register_screen.dart';
import 'package:zuno/features/auth/presentation/widgets/phone_confirm_prompt.dart';
import 'package:zuno/features/auth/presentation/widgets/phone_confirm_sheet.dart';
import 'package:zuno/features/auth/presentation/widgets/phone_confirm_status.dart';

import '../../core/fake_phone_verifier.dart';

User _user({bool confirmed = false, String? phone = '9847043210'}) => User(
  id: 'u1',
  firstName: 'Rahul',
  lastName: 'Menon',
  role: 'Customer',
  emailConfirmed: true,
  phoneNumberConfirmed: confirmed,
  phoneNumber: phone,
);

const _sent = PhoneCodeSent(
  required: true,
  phone: '9847043210',
  expiresInSeconds: 300,
  resendInSeconds: 30,
);

class _FakeAuth implements AuthRepository {
  @override
  Future<void> deleteMyAccount({required String password}) async {}

  _FakeAuth({this.signedIn});

  /// Who a restored session is; set once an account has been made.
  User? signedIn;
  final registered = <String?>[];

  /// Firebase proofs sent with a sign-up, in place of a code.
  final registeredProofs = <String?>[];

  /// What the server says to the code on register; null means it is right.
  String? refuseCode;

  @override
  Future<AuthTokens> register({
    String? email,
    String? phoneNumber,
    required String password,
    required String firstName,
    required String lastName,
    required String role,
    String? phoneCode,
    String? firebaseIdToken,
  }) async {
    registered.add(phoneCode);
    registeredProofs.add(firebaseIdToken);
    if (refuseCode != null) throw UnknownAppException(refuseCode!);
    signedIn = _user(confirmed: phoneCode != null || firebaseIdToken != null);
    return AuthTokens(
      accessToken: 'a',
      refreshToken: 'r',
      accessTokenExpiresAt: DateTime(2030),
      user: signedIn!,
    );
  }

  @override
  Future<User?> restoreSession() async => signedIn;

  @override
  Future<User> getCurrentUser() async => signedIn!;

  @override
  Future<AuthTokens> login({
    required String emailOrPhone,
    required String password,
  }) => throw UnimplementedError();

  @override
  Future<void> logout() => throw UnimplementedError();

  @override
  Future<void> forgotPassword({required String email}) =>
      throw UnimplementedError();

  @override
  Future<void> resetPassword({
    required String token,
    required String newPassword,
  }) => throw UnimplementedError();

  @override
  Future<void> changePassword({
    required String currentPassword,
    required String newPassword,
  }) => throw UnimplementedError();

  @override
  Future<User> updateMyAccount({
    required String firstName,
    required String lastName,
    String? phoneNumber,
  }) => throw UnimplementedError();

  @override
  Future<User> updateMyPhoto({required Uint8List bytes}) =>
      throw UnimplementedError();
}

class _FakePhoneCheck implements PhoneCheckRepository {
  _FakePhoneCheck({
    this.mine = const AccountPhone(
      phone: '9847043210',
      confirmed: false,
      checkOn: true,
    ),
  });

  PhoneCodeSent signUp = _sent;
  AccountPhone mine;
  int signUpCalls = 0;

  /// Who sends the signed-in account's code.
  PhoneCodeProvider myProvider = PhoneCodeProvider.sms;
  int myPhoneReads = 0;
  final sentTo = <String>[];
  final verified = <String>[];

  /// The answer to a code for the signed-in account; null means right.
  String? refuseCode;
  void Function()? onVerified;

  @override
  Future<PhoneCodeSent> sendSignUpCode({
    String? email,
    required String phoneNumber,
    required String password,
    required String firstName,
    required String lastName,
    required String role,
  }) async {
    signUpCalls++;
    return signUp;
  }

  @override
  Future<AccountPhone> getMyPhone() async {
    myPhoneReads++;
    return mine;
  }

  @override
  Future<PhoneCodeSent> sendMyCode(String phone) async {
    sentTo.add(phone);
    return PhoneCodeSent(
      required: true,
      phone: phone,
      expiresInSeconds: 300,
      resendInSeconds: 30,
      provider: myProvider,
    );
  }

  @override
  Future<User> verifyMyCode(
    String phone, {
    String? code,
    String? firebaseIdToken,
  }) async {
    if (refuseCode != null) throw UnknownAppException(refuseCode!);
    verified.add('$phone:${code ?? 'firebase:$firebaseIdToken'}');
    mine = AccountPhone(phone: phone, confirmed: true, checkOn: true);
    onVerified?.call();
    return _user(confirmed: true, phone: phone);
  }
}

void main() {
  late _FakeAuth auth;
  late _FakePhoneCheck phoneCheck;

  void tallScreen(WidgetTester tester) {
    tester.view.physicalSize = const Size(1080, 2600);
    tester.view.devicePixelRatio = 2.5;
    addTearDown(tester.view.reset);
  }

  group('sign-up', () {
    Future<ProviderContainer> openSignUp(WidgetTester tester) async {
      tallScreen(tester);
      await tester.pumpWidget(
        ProviderScope(
          overrides: [
            authRepositoryProvider.overrideWithValue(auth),
            phoneCheckRepositoryProvider.overrideWithValue(phoneCheck),
          ],
          child: const MaterialApp(home: RegisterScreen()),
        ),
      );
      await tester.pumpAndSettle();
      final fields = find.byType(TextFormField);
      await tester.enterText(fields.at(0), 'Priya');
      await tester.enterText(fields.at(1), 'Nair');
      await tester.enterText(fields.at(2), 'priya.nair@example.com');
      await tester.enterText(fields.at(3), '98470 43210');
      await tester.enterText(fields.at(4), 'Strong@123');
      await tester.tap(find.text('Sign up'));
      await tester.pumpAndSettle();
      return ProviderScope.containerOf(
        tester.element(find.byType(RegisterScreen)),
      );
    }

    setUp(() {
      auth = _FakeAuth();
      phoneCheck = _FakePhoneCheck();
    });

    testWidgets('check off: the account is made straight away, no code step', (
      tester,
    ) async {
      phoneCheck.signUp = const PhoneCodeSent.notRequired();
      final container = await openSignUp(tester);

      expect(auth.registered, [null]);
      expect(find.text('Verify your mobile'), findsNothing);
      expect(container.read(authProvider).value, isA<AuthAuthenticated>());
    });

    testWidgets('check on: the code step shows where the code went', (
      tester,
    ) async {
      await openSignUp(tester);

      expect(phoneCheck.signUpCalls, 1);
      expect(auth.registered, isEmpty);
      expect(find.text('Verify your mobile'), findsOneWidget);
      expect(find.text('Step 2 of 2'), findsOneWidget);
      expect(
        find.textContaining('+91 98470 43210', findRichText: true),
        findsOneWidget,
      );
      expect(find.text('The code works for 5 minutes.'), findsOneWidget);
      expect(find.text('Resend in 30s'), findsOneWidget);
    });

    testWidgets('a wrong code shows the server message; typing clears it', (
      tester,
    ) async {
      await openSignUp(tester);
      auth.refuseCode = 'That code is wrong. 2 tries left.';

      await tester.enterText(
        find.byKey(const ValueKey('phone-code')),
        '111111',
      );
      await tester.tap(find.text('Verify and create account'));
      await tester.pumpAndSettle();

      expect(find.text('That code is wrong. 2 tries left.'), findsOneWidget);
      expect(auth.signedIn, isNull);

      await tester.enterText(find.byKey(const ValueKey('phone-code')), '4');
      await tester.pump();
      expect(find.text('That code is wrong. 2 tries left.'), findsNothing);
    });

    testWidgets('the right code makes the account and signs in', (
      tester,
    ) async {
      final container = await openSignUp(tester);

      await tester.enterText(
        find.byKey(const ValueKey('phone-code')),
        '482913',
      );
      await tester.tap(find.text('Verify and create account'));
      await tester.pumpAndSettle();

      expect(auth.registered, ['482913']);
      final state = container.read(authProvider).value;
      expect(state, isA<AuthAuthenticated>());
      expect((state! as AuthAuthenticated).user.phoneNumberConfirmed, isTrue);
    });

    testWidgets('an empty code is not sent', (tester) async {
      await openSignUp(tester);
      await tester.tap(find.text('Verify and create account'));
      await tester.pumpAndSettle();

      expect(find.text('Enter the code we sent.'), findsOneWidget);
      expect(auth.registered, isEmpty);
    });

    testWidgets('Change number goes back with everything still filled in', (
      tester,
    ) async {
      await openSignUp(tester);
      await tester.tap(find.byKey(const ValueKey('phone-change-number')));
      await tester.pumpAndSettle();

      expect(find.text('Verify your mobile'), findsNothing);
      expect(find.text('Priya'), findsOneWidget);
      expect(find.text('priya.nair@example.com'), findsOneWidget);
      expect(find.text('98470 43210'), findsOneWidget);
    });

    testWidgets('a test-mode code is shown so it can be typed', (tester) async {
      phoneCheck.signUp = const PhoneCodeSent(
        required: true,
        phone: '9847043210',
        expiresInSeconds: 300,
        testCode: '123456',
      );
      await openSignUp(tester);

      expect(find.text('Test code: 123456'), findsOneWidget);
      expect(find.text('Resend'), findsOneWidget);
    });
  });

  group('send-code endpoint', () {
    Dio answering(int status, [Map<String, dynamic>? body]) {
      final dio = Dio();
      dio.interceptors.add(
        InterceptorsWrapper(
          onRequest: (options, handler) {
            final response = Response<dynamic>(
              requestOptions: options,
              statusCode: status,
              data: body,
            );
            if (status < 300) return handler.resolve(response);
            handler.reject(
              DioException(
                requestOptions: options,
                response: response,
                type: DioExceptionType.badResponse,
              ),
            );
          },
        ),
      );
      return dio;
    }

    const form = RegisterRequestModel(
      password: 'Strong@123',
      firstName: 'Priya',
      lastName: 'Nair',
      role: 'Customer',
      phoneNumber: '9847043210',
    );

    test('an older server without it (404) means no code is needed', () async {
      final sent = await PhoneCheckRemoteDataSource(
        answering(404),
      ).sendSignUpCode(form);
      expect(sent.required, isFalse);
    });

    test('a sent code is read back', () async {
      final sent = await PhoneCheckRemoteDataSource(
        answering(200, {
          'required': true,
          'phone': '9847043210',
          'expiresInSeconds': 300,
          'resendInSeconds': 30,
        }),
      ).sendSignUpCode(form);
      expect(sent.required, isTrue);
      expect(sent.phone, '9847043210');
      expect(sent.resendInSeconds, 30);
      expect(sent.testCode, isNull);
    });

    test('a taken number comes back as the server said it', () async {
      final call = PhoneCheckRemoteDataSource(
        answering(400, {
          'message': 'One or more validation errors occurred.',
          'errors': {
            'PhoneNumber': [
              'An account with this phone number already exists.',
            ],
          },
        }),
      ).sendSignUpCode(form);
      await expectLater(
        call,
        throwsA(
          isA<ValidationAppException>().having(
            (e) => e.toString(),
            'message',
            'An account with this phone number already exists.',
          ),
        ),
      );
    });
  });

  group('confirming an existing account', () {
    Future<void> openHome(WidgetTester tester) async {
      tallScreen(tester);
      await tester.pumpWidget(
        ProviderScope(
          overrides: [
            authRepositoryProvider.overrideWithValue(auth),
            phoneCheckRepositoryProvider.overrideWithValue(phoneCheck),
          ],
          child: const MaterialApp(
            home: PhoneConfirmPrompt(
              child: Scaffold(body: Center(child: PhoneConfirmStatus())),
            ),
          ),
        ),
      );
      await tester.pumpAndSettle();
      // The sheet waits for the screen to stay clear for a moment before it opens.
      await tester.pump(const Duration(seconds: 2));
      await tester.pumpAndSettle();
    }

    testWidgets('waits for another sheet opened at the same time to close', (
      tester,
    ) async {
      tallScreen(tester);
      await tester.pumpWidget(
        ProviderScope(
          overrides: [
            authRepositoryProvider.overrideWithValue(auth),
            phoneCheckRepositoryProvider.overrideWithValue(phoneCheck),
          ],
          child: MaterialApp(
            home: PhoneConfirmPrompt(
              child: Builder(
                builder: (context) {
                  // Like the area sheet a new customer gets on the first frame.
                  WidgetsBinding.instance.addPostFrameCallback(
                    (_) => showModalBottomSheet<void>(
                      context: context,
                      builder: (_) => const SizedBox(
                        height: 200,
                        child: Text('Find services near you'),
                      ),
                    ),
                  );
                  return const Scaffold(body: SizedBox());
                },
              ),
            ),
          ),
        ),
      );
      await tester.pumpAndSettle();
      await tester.pump(const Duration(seconds: 3));
      await tester.pumpAndSettle();

      expect(find.text('Find services near you'), findsOneWidget);
      expect(find.text('Confirm your mobile number'), findsNothing);

      // The other sheet closes: the mobile one follows on a clear screen.
      Navigator.of(tester.element(find.text('Find services near you'))).pop();
      await tester.pumpAndSettle();
      await tester.pump(const Duration(seconds: 2));
      await tester.pumpAndSettle();

      expect(find.text('Find services near you'), findsNothing);
      expect(find.text('Confirm your mobile number'), findsOneWidget);
    });

    setUp(() {
      auth = _FakeAuth(signedIn: _user());
      phoneCheck = _FakePhoneCheck();
      phoneCheck.onVerified = () => auth.signedIn = _user(confirmed: true);
    });

    testWidgets('asked once after sign-in, with the number to confirm', (
      tester,
    ) async {
      await openHome(tester);

      expect(find.text('Confirm your mobile number'), findsOneWidget);
      expect(
        find.textContaining('+91 98470 43210', findRichText: true),
        findsOneWidget,
      );
      final prefs = await SharedPreferences.getInstance();
      expect(prefs.getBool(PhoneConfirmPrompt.askedKey('u1')), isTrue);
    });

    testWidgets('Later closes it, and it is not asked again', (tester) async {
      await openHome(tester);
      await tester.tap(find.byKey(const ValueKey('phone-confirm-later')));
      await tester.pumpAndSettle();
      expect(find.text('Confirm your mobile number'), findsNothing);

      // The next launch: a fresh home on the same phone.
      final readsBefore = phoneCheck.myPhoneReads;
      await tester.pumpWidget(const SizedBox());
      await openHome(tester);
      expect(find.text('Confirm your mobile number'), findsNothing);
      // Only the Profile row read the number; the prompt did not ask again.
      expect(phoneCheck.myPhoneReads - readsBefore, lessThanOrEqualTo(1));
    });

    testWidgets('not asked while the check is off', (tester) async {
      phoneCheck.mine = const AccountPhone(
        phone: '9847043210',
        confirmed: false,
        checkOn: false,
      );
      await openHome(tester);

      expect(find.text('Confirm your mobile number'), findsNothing);
      expect(
        find.byKey(const ValueKey('phone-status-unconfirmed')),
        findsNothing,
      );
      final prefs = await SharedPreferences.getInstance();
      expect(prefs.getBool(PhoneConfirmPrompt.askedKey('u1')), isNull);
    });

    testWidgets('not asked when the account is already confirmed', (
      tester,
    ) async {
      auth = _FakeAuth(signedIn: _user(confirmed: true));
      await openHome(tester);
      expect(find.text('Confirm your mobile number'), findsNothing);
    });

    testWidgets('Send code, then the code confirms the number', (tester) async {
      await openHome(tester);
      await tester.tap(find.text('Send code'));
      await tester.pumpAndSettle();

      expect(phoneCheck.sentTo, ['9847043210']);
      await tester.enterText(
        find.byKey(const ValueKey('phone-code')),
        '615204',
      );
      await tester.tap(find.text('Verify'));
      await tester.pumpAndSettle();

      expect(phoneCheck.verified, ['9847043210:615204']);
      expect(find.text('Confirm your mobile number'), findsNothing);
      expect(find.text('Mobile number confirmed.'), findsOneWidget);
      expect(
        find.byKey(const ValueKey('phone-status-confirmed')),
        findsOneWidget,
      );
    });

    testWidgets('a wrong code stays in the sheet with the server message', (
      tester,
    ) async {
      phoneCheck.refuseCode =
          'That code has expired. Tap Resend for a new one.';
      await openHome(tester);
      await tester.tap(find.text('Send code'));
      await tester.pumpAndSettle();
      await tester.enterText(
        find.byKey(const ValueKey('phone-code')),
        '000000',
      );
      await tester.tap(find.text('Verify'));
      await tester.pumpAndSettle();

      expect(
        find.text('That code has expired. Tap Resend for a new one.'),
        findsOneWidget,
      );
      expect(find.text('Confirm your mobile number'), findsOneWidget);
    });

    testWidgets('Use a different number sends the code to the one typed', (
      tester,
    ) async {
      await openHome(tester);
      await tester.tap(find.byKey(const ValueKey('phone-confirm-different')));
      await tester.pumpAndSettle();
      await tester.enterText(find.byType(TextFormField), '9037011872');
      await tester.tap(find.text('Send code'));
      await tester.pumpAndSettle();

      expect(phoneCheck.sentTo, ['9037011872']);
      expect(
        find.textContaining('+91 90370 11872', findRichText: true),
        findsOneWidget,
      );
    });
  });

  group('Profile row', () {
    Future<void> pumpRow(WidgetTester tester, AccountPhone phone) async {
      phoneCheck = _FakePhoneCheck(mine: phone);
      auth = _FakeAuth(signedIn: _user());
      await tester.pumpWidget(
        ProviderScope(
          overrides: [
            authRepositoryProvider.overrideWithValue(auth),
            phoneCheckRepositoryProvider.overrideWithValue(phoneCheck),
          ],
          child: const MaterialApp(
            home: Scaffold(body: Center(child: PhoneConfirmStatus())),
          ),
        ),
      );
      await tester.pumpAndSettle();
    }

    testWidgets('confirmed', (tester) async {
      await pumpRow(
        tester,
        const AccountPhone(phone: '9847043210', confirmed: true, checkOn: true),
      );
      expect(find.text('Mobile confirmed'), findsOneWidget);
    });

    testWidgets('not confirmed opens the confirm sheet', (tester) async {
      await pumpRow(
        tester,
        const AccountPhone(
          phone: '9847043210',
          confirmed: false,
          checkOn: true,
        ),
      );
      await tester.tap(find.text('Mobile not confirmed · Confirm'));
      await tester.pumpAndSettle();
      expect(find.text('Confirm your mobile number'), findsOneWidget);
    });

    testWidgets('nothing while the check is off or there is no number', (
      tester,
    ) async {
      await pumpRow(
        tester,
        const AccountPhone(
          phone: '9847043210',
          confirmed: false,
          checkOn: false,
        ),
      );
      expect(find.textContaining('Mobile'), findsNothing);

      await pumpRow(
        tester,
        const AccountPhone(confirmed: false, checkOn: true),
      );
      expect(find.textContaining('Mobile'), findsNothing);
    });
  });

  group('Firebase sends the code', () {
    late FakePhoneVerifier firebase;

    Future<ProviderContainer> openSignUp(WidgetTester tester) async {
      tallScreen(tester);
      await tester.pumpWidget(
        ProviderScope(
          overrides: [
            authRepositoryProvider.overrideWithValue(auth),
            phoneCheckRepositoryProvider.overrideWithValue(phoneCheck),
            phoneVerifierProvider.overrideWithValue(firebase),
          ],
          child: const MaterialApp(home: RegisterScreen()),
        ),
      );
      await tester.pumpAndSettle();
      final fields = find.byType(TextFormField);
      await tester.enterText(fields.at(0), 'Priya');
      await tester.enterText(fields.at(1), 'Nair');
      await tester.enterText(fields.at(2), 'priya.nair@example.com');
      await tester.enterText(fields.at(3), '98470 43210');
      await tester.enterText(fields.at(4), 'Strong@123');
      await tester.tap(find.text('Sign up'));
      await tester.pumpAndSettle();
      return ProviderScope.containerOf(
        tester.element(find.byType(RegisterScreen)),
      );
    }

    setUp(() {
      auth = _FakeAuth();
      phoneCheck = _FakePhoneCheck();
      phoneCheck.signUp = const PhoneCodeSent(
        required: true,
        phone: '9847043210',
        provider: PhoneCodeProvider.firebase,
      );
      firebase = FakePhoneVerifier();
    });

    testWidgets('sign-up: Firebase is asked for the code, with a Resend wait', (
      tester,
    ) async {
      await openSignUp(tester);

      expect(firebase.sent, ['9847043210']);
      expect(find.text('Verify your mobile'), findsOneWidget);
      expect(find.text('Resend in 30s'), findsOneWidget);
      expect(find.byKey(const ValueKey('phone-test-code')), findsNothing);
    });

    testWidgets(
      'sign-up: the right code sends the Firebase proof, not the code',
      (tester) async {
        final container = await openSignUp(tester);

        await tester.enterText(
          find.byKey(const ValueKey('phone-code')),
          '654321',
        );
        await tester.tap(find.text('Verify and create account'));
        await tester.pumpAndSettle();

        expect(firebase.confirmed, ['654321']);
        expect(auth.registered, [null]);
        expect(auth.registeredProofs, ['proof-654321']);
        expect(container.read(authProvider).value, isA<AuthAuthenticated>());
      },
    );

    testWidgets(
      'sign-up: a wrong code shows the Firebase message, and nothing is made',
      (tester) async {
        await openSignUp(tester);

        await tester.enterText(
          find.byKey(const ValueKey('phone-code')),
          '111111',
        );
        await tester.tap(find.text('Verify and create account'));
        await tester.pumpAndSettle();

        expect(find.text(PhoneVerificationMessages.wrongCode), findsOneWidget);
        expect(auth.registeredProofs, isEmpty);
        expect(auth.signedIn, isNull);
      },
    );

    testWidgets(
      'sign-up: the phone reading the SMS fills it in and carries on',
      (tester) async {
        final container = await openSignUp(tester);

        firebase.readByPhone('654321');
        await tester.pumpAndSettle();

        expect(auth.registeredProofs, ['proof-654321']);
        expect(container.read(authProvider).value, isA<AuthAuthenticated>());
      },
    );

    testWidgets('sign-up: Resend asks Firebase again, not the server', (
      tester,
    ) async {
      await openSignUp(tester);
      await tester.pump(const Duration(seconds: 31));
      await tester.pumpAndSettle();

      await tester.tap(find.byKey(const ValueKey('phone-code-resend')));
      await tester.pumpAndSettle();

      expect(firebase.resent, ['9847043210']);
      expect(phoneCheck.signUpCalls, 1);
      expect(find.text('Resend in 30s'), findsOneWidget);
    });

    testWidgets(
      'sign-up: Firebase refusing to send stays on the form with why',
      (tester) async {
        firebase.refuseSend = PhoneVerificationMessages.tooMany;
        await openSignUp(tester);

        expect(find.text('Verify your mobile'), findsNothing);
        expect(find.text(PhoneVerificationMessages.tooMany), findsOneWidget);
      },
    );

    testWidgets('a build without Firebase says to update the app', (
      tester,
    ) async {
      firebase.available = false;
      await openSignUp(tester);

      expect(find.text('Verify your mobile'), findsNothing);
      expect(find.text(PhoneVerificationMessages.notSetUp), findsOneWidget);
      expect(auth.registered, isEmpty);
    });

    testWidgets('the confirm sheet confirms with the Firebase proof', (
      tester,
    ) async {
      auth = _FakeAuth(signedIn: _user());
      phoneCheck.myProvider = PhoneCodeProvider.firebase;
      tallScreen(tester);
      await tester.pumpWidget(
        ProviderScope(
          overrides: [
            authRepositoryProvider.overrideWithValue(auth),
            phoneCheckRepositoryProvider.overrideWithValue(phoneCheck),
            phoneVerifierProvider.overrideWithValue(firebase),
          ],
          child: MaterialApp(
            home: Scaffold(
              body: Builder(
                builder: (context) => TextButton(
                  onPressed: () =>
                      showPhoneConfirmSheet(context, phone: '9847043210'),
                  child: const Text('open'),
                ),
              ),
            ),
          ),
        ),
      );
      await tester.tap(find.text('open'));
      await tester.pumpAndSettle();

      await tester.tap(find.text('Send code'));
      await tester.pumpAndSettle();
      expect(phoneCheck.sentTo, ['9847043210']);
      expect(firebase.sent, ['9847043210']);

      await tester.enterText(
        find.byKey(const ValueKey('phone-code')),
        '654321',
      );
      await tester.tap(find.text('Verify'));
      await tester.pumpAndSettle();

      expect(phoneCheck.verified, ['9847043210:firebase:proof-654321']);
      expect(find.text('Confirm your mobile number'), findsNothing);
    });
  });
}
