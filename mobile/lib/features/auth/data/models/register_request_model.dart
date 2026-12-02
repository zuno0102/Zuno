import 'package:json_annotation/json_annotation.dart';

part 'register_request_model.g.dart';

@JsonSerializable(includeIfNull: false, createFactory: false)
class RegisterRequestModel {
  const RegisterRequestModel({
    required this.password,
    required this.firstName,
    required this.lastName,
    required this.role,
    this.email,
    this.phoneNumber,
    this.phoneCode,
    this.firebaseIdToken,
  });

  final String? email;
  final String? phoneNumber;

  /// The SMS code sent to [phoneNumber]; left out when the server's check is off.
  final String? phoneCode;

  /// Google's proof of [phoneNumber], in place of [phoneCode] when Firebase sent the code.
  final String? firebaseIdToken;
  final String password;
  final String firstName;
  final String lastName;
  final String role;

  Map<String, dynamic> toJson() => _$RegisterRequestModelToJson(this);
}
